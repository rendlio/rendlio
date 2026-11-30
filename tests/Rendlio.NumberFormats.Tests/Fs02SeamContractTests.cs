using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02's five reconciliation seams, pinned against the repo that has to honour them.
/// <para>
/// Five FS-vs-FS disagreements were settled in FS-02's text rather than by inference: colours
/// cross the module boundary as bare <c>uint</c>; the two hostile limits are registered in
/// FS-12 §5 with an explicit no-override ruling; the module reports by <b>returning</b>
/// diagnostics instead of holding a <see cref="ReportBuilder"/>; unrecognised bracketed
/// modifiers take the <c>B1</c>/<c>B2</c> treatment; and §16 accounts for every built-in
/// <c>numFmtId</c> in 0–58. Every one of those answers lives in Markdown, and nothing in the
/// build stops it drifting from the other modules or from the code it describes.
/// </para>
/// <para>
/// That matters more here than for a settled module. §1 is the surface the number-format engine
/// gets implemented from verbatim, and <c>src/Rendlio.NumberFormats</c> is still empty: a seam
/// that drifts before the code lands is not a documentation nit, it is a wrong implementation.
/// These tests are FS-02's counterpart of <c>Fs12OpenDecisionTests</c> and
/// <c>Fs01ColorTableTests</c> — the document is the oracle, and the repo has to match it.
/// </para>
/// </summary>
public sealed class Fs02SeamContractTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";
    private const string FsDirectory = "docs/FS";
    private const string Registry = "spec/features.yaml";
    private const string PaletteSource = "src/Rendlio.Model/IndexedPalette.cs";
    private const string BuiltInsSource = "src/Rendlio.Model/BuiltInNumberFormats.cs";
    private const string LimitsSource = "src/Rendlio.Ooxml/ResourceLimits.cs";
    private const string NumberFormatsProject = "src/Rendlio.NumberFormats/Rendlio.NumberFormats.csproj";
    private const string ReportProject = "src/Rendlio.Report/Rendlio.Report.csproj";
    private const string NumberFormatsSources = "src/Rendlio.NumberFormats";

    /// <summary>§9's render suite — the site FS-02's OPEN-23 and OPEN-24 rows name.</summary>
    private const string FractionTests =
        "tests/Rendlio.NumberFormats.Tests/FractionSectionRenderingTests.cs";

    /// <summary>§8's render suite, swept beside §9's because the renumber reached both files.</summary>
    private const string ScientificTests =
        "tests/Rendlio.NumberFormats.Tests/ScientificSectionRenderingTests.cs";

    /// <summary>The fixture README OPEN-23's task names alongside the suite.</summary>
    private const string FractionReadme = "spec/fixtures/NUM/fractions/README.md";

    /// <summary>§12's suite — the site FS-02's OPEN-6 row names for the ordering reading it ships.</summary>
    private const string TextTests = "tests/Rendlio.NumberFormats.Tests/TextSectionTests.cs";

    /// <summary>The fixture README OPEN-6's task names alongside the suite.</summary>
    private const string TextAtReadme = "spec/fixtures/NUM/text-at/README.md";

    /// <summary>
    /// The trees outside <c>docs/FS</c> that cite FS-02's Open-decisions register by name. Roots
    /// rather than file names, so a preset, a schema or a NUM fixture added later is swept without
    /// this list being edited — <c>schemas/</c> is here because a renumber once missed it and
    /// nothing in the tree noticed.
    /// </summary>
    private static readonly string[] QualifiedCitationRoots =
    [
        "schemas",
        "spec/regional-profiles",
        "spec/fixtures/NUM",
    ];

    /// <summary>The sentence FS-12 §5 rests its no-override ruling on.</summary>
    private const string OverrideUniversal = "Every override in the rows above decides";

    /// <summary>
    /// The work-item marker RE-124 stamped on every site that deferred §4's feature id, so that
    /// grepping for it was the registering WI's completion check.
    /// </summary>
    private const string RetiredMarker = "bdf52a17";

    /// <summary>
    /// A row of FS-02's §Warning codes table: <c>| code | severity | template | when |</c>. FS-02
    /// prints the template unquoted, unlike FS-12's, so the cell boundaries are all there is.
    /// </summary>
    private static readonly Regex WarningRow = new(
        @"^\|\s*(?<code>W2[0-9]{3})\s*\|\s*(?<severity>[a-z]+)\s*\|(?<template>(?:\\.|[^|\\])*)\|(?<when>(?:\\.|[^|\\])*)\|",
        RegexOptions.Multiline);

    /// <summary>One <c>id</c> + <c>`code`</c> pair of §16's table; each row prints two.</summary>
    private static readonly Regex BuiltInPair = new(
        @"\|\s*(?<id>[0-9]{1,2})\s*\|\s*`(?<code>[^`]+)`",
        RegexOptions.None);

    /// <summary>§16's reserved-block sentence, where the reserved ranges are declared.</summary>
    private static readonly Regex ReservedBlocks = new(
        @"^Ids (?<a1>[0-9]+)–(?<a2>[0-9]+) and (?<b1>[0-9]+)–(?<b2>[0-9]+) are reserved",
        RegexOptions.Multiline);

    /// <summary>
    /// One row of §16.2's alias table: a reserved id or range, and the built-in id it resolves as.
    /// The alias is what replaced the two fallback code strings §16 used to spell, so this is the
    /// regex that reads the second half of the partition.
    /// </summary>
    private static readonly Regex AliasRow = new(
        @"^\|\s*(?<ids>[0-9]+(?:–[0-9]+)?(?:,\s*[0-9]+(?:–[0-9]+)?)*)\s*\|\s*id \*\*(?<alias>[0-9]+)\*\*\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// §16.3's lead-in, which states how many bullets follow it. The count group is a word because
    /// the subsection spells its cardinals out, and it is deliberately unanchored: the phrase has
    /// to be unique in the document for this to read the one the bullets belong to, which is
    /// asserted rather than assumed.
    /// </summary>
    private static readonly Regex ConsequenceLeadIn = new(
        @"(?<count>[A-Za-z]+) things follow, and they are stated rather than left to be derived:",
        RegexOptions.None);

    /// <summary>A member line of §1's <c>DiagnosticKind</c> index: member, code, feature id, status.</summary>
    private static readonly Regex DiagnosticKindMember = new(
        @"^\s{4}(?<member>[A-Za-z][A-Za-z0-9]*)[,\s}]+//\s*(?<code>W2[0-9]{3})\s*\|(?<id>[^|]*)\|(?<status>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>An <c>Open decisions</c> row: <c>| OPEN-n | question | discovery task |</c>.</summary>
    private static readonly Regex OpenRow = new(
        @"^\|\s*OPEN-(?<number>[0-9]+)\s*\|(?<question>[^|]*)\|(?<task>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>
    /// A test class an Open-decisions row names as the site that pins the reading it ships — the
    /// <c>the pinned sites are …</c> and <c>re-point … at it</c> clauses. Backtick-bounded, so prose
    /// that merely mentions a suite in passing does not make it that row's pinned site, and the
    /// member is captured separately because one of the three rows names a single test method.
    /// </summary>
    private static readonly Regex PinnedTestClass = new(
        @"`(?<class>[A-Za-z][A-Za-z0-9]*Tests)(?<member>\.[A-Za-z_][A-Za-z0-9_]*)?`",
        RegexOptions.None);

    /// <summary>An <c>OPEN-n</c> citation, wherever a source file or a fixture README makes one.</summary>
    private static readonly Regex OpenCitation = new(
        @"OPEN-(?<number>[0-9]+)",
        RegexOptions.None);

    /// <summary>
    /// A citation that names FS-02's register and then a row of it — the only form whose number
    /// this module's table is the oracle for. Bold and <c>&lt;b&gt;</c> are admitted because the
    /// citing files are Markdown, JSON and doc comments, and the gap is <c>\s+</c> so a citation
    /// broken over two prose lines is still read.
    /// </summary>
    private static readonly Regex QualifiedOpenCitation = new(
        @"FS-02\s+(?:\*\*|<b>)?OPEN-(?<number>[0-9]+)",
        RegexOptions.None);

    /// <summary>
    /// A row of the register as a <i>citable</i> row, which is <see cref="OpenLine"/>'s set plus
    /// the rows that have been struck. The convention on resolving a row is to keep its number in
    /// the table and strike it — <c>| ~~OPEN-13~~ **RESOLVED** (RE-392) |</c> in FS-06 — and four
    /// modules carry such rows today: FS-06 (1, 13, 18), FS-08 (1, 3) and FS-10 (8) in this
    /// <c>OPEN-n</c> form, and FS-04 in the bare-numeric form its own register uses. A citation of
    /// a struck row is correct, so a register read without them would call it dead; FS-02 has none
    /// yet, which is exactly why this has to be written before it does.
    /// </summary>
    private static readonly Regex CitableOpenRow = new(
        @"^\|\s*~{0,2}OPEN-(?<number>[0-9]+)~{0,2}[\s|]",
        RegexOptions.None);

    /// <summary>
    /// An Open-decisions row identified by its number alone, for the reads that need the row's whole
    /// line. <see cref="OpenRow"/> splits the row into cells and cannot be used where the text may
    /// contain a pipe of its own — OPEN-22's <c>|v|</c> is one.
    /// </summary>
    private static readonly Regex OpenLine = new(
        @"^\|\s*OPEN-(?<number>[0-9]+)\s*\|",
        RegexOptions.None);

    /// <summary>A row of FS-12 §5's registry: <c>| limit | env | cli | default | on breach |</c>.</summary>
    private static readonly Regex LimitRow = new(
        @"^\|\s*(?<limit>[^|]+)\|(?<env>[^|]*)\|(?<cli>[^|]*)\|(?<fallback>[^|]*)\|(?<breach>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>Any <c>RENDLIO_*</c> override name, wherever it is mentioned.</summary>
    private static readonly Regex OverrideName = new(
        @"RENDLIO_[A-Z0-9_]+",
        RegexOptions.None);

    /// <summary>
    /// FS-12 §5's ruling naming how many of its override rows let the conversion proceed —
    /// "There is exactly one exception", "there are exactly four exceptions".
    /// </summary>
    /// <remarks>
    /// The count is written as a word rather than a digit so
    /// <see cref="FS12s_named_exception_to_the_override_argument_is_the_only_one_its_table_has"/>
    /// can read it, and both grammatical numbers are admitted because the claim is arithmetic and
    /// its grammar is not. What is <em>not</em> admitted is a vague quantifier: the ruling argued
    /// from a universal once and its own table refuted it, so the replacement has to be a number.
    /// </remarks>
    private static readonly Regex ExceptionCount = new(
        @"[Tt]here (?:is|are) exactly (?<count>[a-z]+) exceptions?",
        RegexOptions.None);

    /// <summary>
    /// A <c>{name}</c> or <c>{name:spec}</c> hole as an FS module writes it, against the code's
    /// <c>{0}</c>. The format specifier is captured separately because it has to survive the
    /// conversion: dropping <c>:X4</c> is exactly the bug §1 consequence 3 is about.
    /// </summary>
    private static readonly Regex NamedPlaceholder = new(
        @"\{[A-Za-z][A-Za-z0-9]*(?<spec>:[^}]+)?\}",
        RegexOptions.None);

    /// <summary>A registry feature id, as the FS modules and the registry both spell them.</summary>
    private static readonly Regex FeatureIdReference = new(
        @"(?<![A-Za-z0-9-])F-[A-Z]{2,4}-[a-z0-9]+(?:-[a-z0-9]+)*",
        RegexOptions.None);

    /// <summary>
    /// A row of FS-02's §Fixtures table: <c>| NUM/name | the ids it evidences | what it asserts |</c>.
    /// The second cell is prose for the two rows that carry no id (<c>NUM/invalid-formats</c> is
    /// "grammar, and every compile-time diagnostic"), which is why the ids are extracted from it
    /// with <see cref="FeatureIdReference"/> rather than split on the comma.
    /// </summary>
    private static readonly Regex FixtureRow = new(
        @"^\|\s*(?<fixture>NUM/[a-z0-9-]+)\s*\|(?<ids>[^|]*)\|",
        RegexOptions.Multiline);

    /// <summary>
    /// Every way FS-02 used to refer to §4's unrecognised-bracketed-modifier feature id without
    /// naming it, kept as a regression guard now that the id is registered and spelled. A
    /// placeholder here is a reference §1's index cannot answer, and REG001 cannot catch it: the
    /// gate only sees ids that ARE spelled, so an id demoted back to prose passes the build.
    /// </summary>
    private static readonly Regex DeferredIdSite = new(
        @"§4's new id|new\*{0,2} ?\*{0,2}NUM feature id|against a new id|unregistered modifier id",
        RegexOptions.None);

    /// <summary>
    /// The number words FS-02's notes count their own cross-references with. Matched
    /// case-insensitively: a count word that opens a table cell is capitalised.
    /// </summary>
    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1,
        ["two"] = 2,
        ["three"] = 3,
        ["four"] = 4,
        ["five"] = 5,
        ["six"] = 6,
        ["seven"] = 7,
        ["eight"] = 8,
        ["nine"] = 9,
        ["ten"] = 10,
        ["eleven"] = 11,
        ["twelve"] = 12,
        ["thirteen"] = 13,
    };

    // ---- Seam 1: colours cross the boundary as bare uint ----

    [Fact]
    public void No_FS_module_names_a_colour_type_no_FS_defines()
    {
        // RgbaColor was FS-02's own invention: FS-00 §6 fixes colours as sRGB RGBA uint
        // 0xRRGGBBAA and no FS declares a type by that name, so §1 could not be implemented as
        // printed. The sweep is over the whole FS tree because the next module wanting a colour
        // across a leaf boundary is the one that would reintroduce it.
        List<string> offenders =
        [
            .. Directory.EnumerateFiles(RepoPaths.File(FsDirectory), "*.md")
                .Where(static path => File.ReadAllText(path).Contains("RgbaColor", StringComparison.Ordinal))
                .Select(static path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void FS02s_module_boundary_carries_colours_as_bare_uint()
    {
        // The three declaration sites, and the sentence that says why they are what they are.
        // FS-00 §4 makes Rendlio.NumberFormats a leaf, so naming Rgba or IrColor here would be
        // unbuildable — which is how the invented type name survived unnoticed for so long.
        string fs02 = RepoPaths.Text(Fs02);

        fs02.ShouldContain("uint? ColorOverride");
        fs02.ShouldContain("IReadOnlyList<uint> palette");
        fs02.ShouldContain("uint? Color, bool TwelveHour");
        fs02.ShouldContain("0xRRGGBBAA");
        fs02.ShouldContain("IndexedPalette.LegacyValues");
    }

    [Fact]
    public void The_IndexedPalette_remark_names_the_type_FS02_now_declares()
    {
        // A public member's <remarks> is consumer-facing IntelliSense text, and this one quotes
        // FS-02 §1's parameter type. It was true while FS-02 said RgbaColor and false the moment
        // FS-02 stopped — a false fact shipped in the package. The leaf-library rationale around
        // it is still correct and has to survive the correction.
        string palette = RepoPaths.Text(PaletteSource);

        palette.ShouldNotContain("RgbaColor");
        palette.ShouldContain("IReadOnlyList&lt;uint&gt;");
        palette.ShouldContain("leaf library and must never reference");
    }

    [Fact]
    public void The_BuiltInNumberFormats_remark_matches_the_section_16_this_WI_landed()
    {
        // The same defect class as the remark above, on a second public type, and the reason this
        // fact exists at all: the old wording ("the missing rows are a gap in FS-02's table rather
        // than a gap in the set") was true while §16 printed nothing for 41–44 and false the moment
        // §16 declared itself the complete 0–58 index and gave those four a fallback. Stale here is
        // worse than merely wrong — it tells a reader FS-02 has a hole to fill, which is the one
        // action OPEN-12 and the clean-room rule forbid. Nothing guarded it, so it went stale
        // unnoticed when the file arrived from main mid-WI; this is that guard.
        string builtIns = RepoPaths.Text(BuiltInsSource);

        builtIns.ShouldNotContain("gap in FS-02's table");
        builtIns.ShouldContain("OPEN-12");

        // The conclusions the correction had to preserve, not just the clause it replaced.
        builtIns.ShouldContain("0–58 with no holes");
        builtIns.ShouldContain("MaxId = 58");
        builtIns.ShouldContain("Nothing here depends on their codes");

        // And the basis, so the remark cannot quote a §16 that no longer says this.
        RepoPaths.Text(Fs02).ShouldContain("complete index for the id space 0–58");
    }

    // ---- Seam 2: the two limits, registered centrally, deliberately untunable ----

    [Fact]
    public void FS12s_registry_owns_both_FS02_limits_with_FS02s_numbers()
    {
        // FS-12 §5 calls itself the single source of truth for every quantitative limit, so an
        // FS-02 limit that lives only in FS-02 is a limit no operator can look up. Both numbers
        // are asserted from both sides: a row registered with a rounded-off default would
        // otherwise publish a different limit from the one the module enforces.
        Dictionary<string, Match> rows = LimitRows();

        Match length = rows.Values.Single(static row =>
            row.Groups["limit"].Value.Contains("Number-format code length", StringComparison.Ordinal));
        Match cache = rows.Values.Single(static row =>
            row.Groups["limit"].Value.Contains("Compiled-format cache entries", StringComparison.Ordinal));

        length.Groups["fallback"].Value.ShouldContain("255 UTF-16 units");
        length.Groups["breach"].Value.ShouldContain("W2109");
        length.Groups["breach"].Value.ShouldContain("FS-02 §4");
        cache.Groups["fallback"].Value.ShouldContain("10,000");
        cache.Groups["breach"].Value.ShouldContain("FS-02 §5");

        // …and FS-02's two defining sites plus its Traceability row cite the registry back, so
        // neither document can be read without finding the other.
        string fs02 = RepoPaths.Text(Fs02);
        fs02.ShouldContain("255 UTF-16 units");
        fs02.ShouldContain("10 000-entry cache capacity");
        Regex.Count(fs02, "FS-12 §5", RegexOptions.None)
            .ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public void The_no_override_ruling_is_stated_and_no_such_override_exists()
    {
        // The ruling has to be legible in both documents, because the fuzz front is told to
        // honour whatever this seam decided. And it has to stay true of the code: FS-12 states
        // these are not ResourceLimits fields and carry no environment knob, so an env read
        // appearing inside the module later is exactly the drift worth catching.
        RepoPaths.Text(Fs12).ShouldContain("Neither row takes a `RENDLIO_MAX_*` override");
        RepoPaths.Text(Fs02).ShouldContain("neither takes a `RENDLIO_MAX_*` override");

        string[] forbidden = ["MaxFormatCode", "MaxNumberFormat", "MaxFormatCache", "MaxCompiledFormat"];
        string limits = RepoPaths.Text(LimitsSource);
        foreach (string field in forbidden)
        {
            limits.ShouldNotContain(
                field,
                customMessage: $"'{LimitsSource}' gained a '{field}' member. FS-12 §5 states the "
                    + "two FS-02 limits are not ResourceLimits fields and carry no override; "
                    + "wiring one is a Feature WI and an FS-12 edit, not a silent addition.");
        }

        foreach (string source in RepoPaths.Sources(NumberFormatsSources))
        {
            File.ReadAllText(source).ShouldNotContain(
                "GetEnvironmentVariable",
                customMessage: $"'{RepoPaths.Relative(source)}' reads the environment. FS-12 §5 "
                    + "ruled both FS-02 limits deliberately untunable because a per-environment "
                    + "cap changes rendered output (FS-00 §3 R4).");
        }
    }

    [Fact]
    public void FS12s_reason_for_declining_the_override_holds_against_its_own_table()
    {
        // The ruling rests on a universally quantified claim about the rows above it. A universal
        // claim its own table refutes is worse than no reason at all: the next module with a
        // limit reads it, believes overrides are always conversion-refusing, and rules the same
        // way where the argument does not hold. So if the paragraph quantifies over every
        // override, every override row must in fact refuse the conversion (exit 4).
        if (!RepoPaths.Text(Fs12).Contains(OverrideUniversal, StringComparison.Ordinal))
        {
            return;
        }

        List<string> counterexamples =
        [
            .. LimitRows().Values
                .Where(static row => OverrideName.IsMatch(row.Groups["env"].Value))
                .Where(static row => !row.Groups["breach"].Value.Contains("exit 4", StringComparison.Ordinal))
                .Select(static row => OverrideName.Match(row.Groups["env"].Value).Value
                    + " → " + row.Groups["breach"].Value.Trim())
                .Order(StringComparer.Ordinal),
        ];

        counterexamples.ShouldBeEmpty(
            $"FS-12 §5 states \"{OverrideUniversal} whether the conversion proceeds at all "
            + "(exit 4) and so cannot change a rendered document\", and rules out an override for "
            + "the 255-unit limit on that ground. Its own table already carries override(s) that "
            + "let the conversion proceed and change what is rendered.");
    }

    [Fact]
    public void FS12s_named_exception_to_the_override_argument_is_the_only_one_its_table_has()
    {
        // The refuted universal was replaced by a claim that names its counterexample instead of
        // quantifying over the table: "There is exactly one exception ... RENDLIO_MAX_IMAGE_PIXELS".
        // That is the better claim and the easier one to falsify — but the test above can no
        // longer defend it, because it fires only while the universal is present and now returns
        // early. This is the inverse check that replaces it: the override rows that let the
        // conversion proceed must be exactly the ones the ruling names.
        //
        // It breaks in both directions that matter. A second warn-and-continue override would
        // make "exactly one" false and re-open the hole the universal left — the next module with
        // a limit reads this paragraph and rules the same way. And the named row's own
        // consequence is unsettled: the ruling itself cites OPEN-3 on skip-vs-abort, so if that
        // lands on abort the exception disappears and the paragraph describes a table it no
        // longer has.
        string ruling = Section(
            RepoPaths.Text(Fs12),
            "Neither row takes a `RENDLIO_MAX_*` override",
            "Both are one-way ratchets");

        List<string> proceed =
        [
            .. LimitRows().Values
                .Where(static row => OverrideName.IsMatch(row.Groups["env"].Value))
                .Where(static row => !row.Groups["breach"].Value.Contains("exit 4", StringComparison.Ordinal))
                .Select(static row => OverrideName.Match(row.Groups["env"].Value).Value)
                .Order(StringComparer.Ordinal),
        ];

        string listed = proceed.Count == 0 ? "(none)" : string.Join(", ", proceed);

        // Singular or plural, because the count is the subject and its grammar is not: the ruling
        // named one exception when only `RENDLIO_MAX_IMAGE_PIXELS` proceeded, and names four now
        // that FS-04 §8's three CF caps sit in the same table. What has to hold either way is that
        // the number is written down, matches the table, and is spelled as a word this test can
        // read — a digit or a vague "several" is the universal's failure returning by stealth.
        ExceptionCount.IsMatch(ruling).ShouldBeTrue(
            customMessage: "FS-12 §5's no-override ruling no longer names how many of its "
                + "override rows let the conversion proceed. It argued from a universal once "
                + "and its own table refuted it; a count that is not written down cannot be "
                + $"checked at all. Rows that proceed today: {listed}.");

        int claimed = CountedWord(ruling, ExceptionCount.ToString());
        proceed.Count.ShouldBe(
            claimed,
            customMessage: $"FS-12 §5 declines a `RENDLIO_MAX_*` override for the 255-unit limit "
                + $"on the ground that exactly {NumberWord(claimed)} of the overrides in its table "
                + $"let the conversion proceed and change what is rendered, but {proceed.Count} do: "
                + $"{listed}. Either a new row broke the argument, or a named row's "
                + "breach changed (OPEN-3) and the exception it describes is gone.");

        foreach (string name in proceed)
        {
            ruling.ShouldContain(
                name,
                customMessage: $"`{name}` lets the conversion proceed and change what is drawn, "
                    + "but FS-12 §5's ruling never names it. The ruling's whole method is to "
                    + "name its exceptions rather than quantify over the table, so an unnamed "
                    + "one is the universal's failure returning by the back door.");
        }
    }

    // ---- Seam 3: the module returns diagnostics, it does not hold a ReportBuilder ----

    [Fact]
    public void NumberFormats_and_Report_are_still_the_leaf_projects_the_ruling_assumes()
    {
        // Both halves of the Seam 3 reasoning are facts about these two project files. FS-02
        // rejected giving the engine a ReportBuilder *because* FS-00 §4 makes NumberFormats a
        // leaf, and recorded that the rejected candidate would not have cycled *because* Report
        // is itself reference-free. Either project gaining a reference retires an argument FS-02
        // is still printing as its reason.
        RepoPaths.Text(NumberFormatsProject).ShouldNotContain("ProjectReference");
        RepoPaths.Text(ReportProject).ShouldNotContain("ProjectReference");

        foreach (string source in RepoPaths.Sources(NumberFormatsSources))
        {
            File.ReadAllText(source).ShouldNotContain(
                "using Rendlio.Report",
                customMessage: $"'{RepoPaths.Relative(source)}' reaches into Rendlio.Report. "
                    + "FS-02 §1 rules that diagnostics travel out in the return value precisely "
                    + "so this module never does.");
        }
    }

    [Fact]
    public void FS02s_diagnostic_index_covers_its_warning_table_exactly_once()
    {
        // §1 calls the DiagnosticKind comments "the exhaustive index" the report adapter looks up
        // rather than derives, and §5's carrier table says which code rides on which return
        // value. Three tables, one fact: a code in one and missing from another is either a
        // decision that cannot be reported or a report entry nothing raises.
        string fs02 = RepoPaths.Text(Fs02);
        string[] published =
        [
            .. WarningRow.Matches(fs02).Select(static row => row.Groups["code"].Value).Order(StringComparer.Ordinal),
        ];
        published.Distinct(StringComparer.Ordinal).Count().ShouldBe(published.Length);

        MatchCollection members = DiagnosticKindMember.Matches(fs02);
        string[] indexed =
        [
            .. members.Select(static member => member.Groups["code"].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        // W2112 and W2113 are published and deliberately absent from the index: §16.3 and §16.4
        // raise them only at id → code resolution, upstream of Compile, so there is no
        // CompiledFormat for a DiagnosticKind to ride on. W2103 is in the index because its OTHER
        // half — §15 rule 1's LCID high bits — does fire inside Compile; neither of these has such
        // a half.
        //
        // The exemption is asserted, not assumed: §1's own comment has to still declare it, and
        // the list is exact, so a THIRD code quietly dropping out of the index fails here.
        string[] upstreamOnly = ["W2112", "W2113"];
        fs02.ShouldContain(
            "and all of W2112",
            Case.Sensitive,
            "§1's DiagnosticKind comment no longer declares W2112 absent from the index");
        fs02.ShouldContain(
            "and W2113, are NOT members of this enum",
            Case.Sensitive,
            "§1's DiagnosticKind comment no longer declares W2113 absent from the index");
        indexed.ShouldBe([.. published.Except(upstreamOnly, StringComparer.Ordinal)]);

        // W2103 is the one code the carrier table splits, because §15 rule 1 raises it inside
        // Compile while §16 raises it upstream at id → code resolution. Every other code rides on
        // exactly one carrier, or the caching rule cannot say how often it is reported.
        List<string> carried =
        [
            .. CarrierRows().SelectMany(static row =>
                Regex.Matches(row, "W2[0-9]{3}", RegexOptions.None)
                    .Select(static match => match.Value)),
        ];
        carried.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ShouldBe(published);
        carried.Count(static code => string.Equals(code, "W2103", StringComparison.Ordinal)).ShouldBe(2);
        carried.Where(static code => !string.Equals(code, "W2103", StringComparison.Ordinal))
            .GroupBy(static code => code, StringComparer.Ordinal)
            .ShouldAllBe(group => group.Count() == 1);

        // §1 prints the arithmetic over its own members, so it goes stale the moment a child adds
        // one — and the count is what tells the adapter author how many ids to wire.
        int withId = members.Count(static member =>
            !member.Groups["id"].Value.Contains("no id", StringComparison.Ordinal));
        string arithmetic = $"{NumberWord(withId)} of the {NumberWord(members.Count)} members carry an id and a status";
        fs02.Contains(arithmetic, StringComparison.OrdinalIgnoreCase).ShouldBeTrue(
            customMessage: $"§1's DiagnosticKind index has {members.Count} members, {withId} of "
                + $"them carrying a feature id, so its prose should read \"{arithmetic}\".");

        // A member either grades a feature or it does not; a half-filled row is unimplementable.
        foreach (Match member in members)
        {
            bool hasId = !member.Groups["id"].Value.Contains("no id", StringComparison.Ordinal);
            bool hasStatus = !member.Groups["status"].Value.Contains("Status = null", StringComparison.Ordinal);
            hasStatus.ShouldBe(hasId, member.Groups["member"].Value);
        }
    }

    [Fact]
    public void The_report_adapters_lookup_is_FS02s_own_DiagnosticKind_index()
    {
        // §1 consequence 1: "the adapter looks it up, it never derives it", and §1's DiagnosticKind
        // comments are where it is written down. Fs02ReportAdapter.FeatureId is that table in C#,
        // and this is the double entry between the two — without it, a member whose id moved in the
        // FS would keep being reported against the old one and every fixture asserting the old id
        // would agree.
        string fs02 = RepoPaths.Text(Fs02);
        MatchCollection members = DiagnosticKindMember.Matches(fs02);
        members.Count.ShouldBe(Enum.GetValues<DiagnosticKind>().Length);

        var seen = new List<DiagnosticKind>();
        foreach (Match member in members)
        {
            string name = member.Groups["member"].Value;
            DiagnosticKind kind = Enum.Parse<DiagnosticKind>(name, ignoreCase: false);
            seen.Add(kind);

            string stated = member.Groups["id"].Value.Trim();
            string? mapped = Fs02ReportAdapter.FeatureId(kind);

            if (stated.Contains("no id", StringComparison.Ordinal))
            {
                mapped.ShouldBeNull(
                    customMessage: $"§1's index marks {name} \"no id\" and the adapter reports it "
                        + $"against '{mapped}'.");
                continue;
            }

            mapped.ShouldBe(
                stated,
                customMessage: $"§1's index reports {name} against '{stated}' and the adapter "
                    + $"against '{mapped}'.");

            // An id §1 names has to be one the registry carries, or the ReportBuilder.Add the
            // adapter performs would throw at the decision point rather than record it.
            Features.IsRegistered(stated).ShouldBeTrue(stated);
        }

        // Exhaustive both ways: an enum member §1 does not index has no id decided anywhere.
        seen.Order().ShouldBe(Enum.GetValues<DiagnosticKind>().Order());
    }

    [Fact]
    public void The_report_adapter_spells_a_compile_time_location_the_way_FS02_pins_it()
    {
        // FormatDiagnostic's own remarks pin the spelling — `numFmt:<code>` truncated to
        // NumberFormatLimits.DiagnosticCodeExcerptLength — precisely so every caller renders the
        // same string. There is one caller today and it is a test one, which is exactly when a
        // pinned spelling drifts unnoticed.
        string source = RepoPaths.Text("src/Rendlio.NumberFormats/FormatDiagnostic.cs");
        source.ShouldContain("ReportLocation.ForObject(null, \"numFmt:&lt;code&gt;\")");
        source.ShouldContain("DiagnosticCodeExcerptLength");

        ReportLocation shortCode = Fs02ReportAdapter.Location("ggg0");
        shortCode.Sheet.ShouldBeNull();
        shortCode.Ref.ShouldBeNull();
        shortCode.ObjectId.ShouldBe("numFmt:ggg0");

        int limit = NumberFormatLimits.DiagnosticCodeExcerptLength;
        string longCode = new('0', limit + 10);
        Fs02ReportAdapter.Location(longCode).ObjectId
            .ShouldBe(Fs02ReportAdapter.LocationPrefix + new string('0', limit));
    }

    [Fact]
    public void FS02s_diagnostic_vocabularies_are_the_FS09_subsets_it_claims()
    {
        // §1 spells DiagnosticStatus and DiagnosticSeverity locally rather than referencing
        // Rendlio.Report's enums — being a leaf, it has to — and states that each value maps 1:1
        // onto FS-09's and that the omissions are deliberate. Both halves are checkable, and a
        // new FeatureStatus member would silently turn "deliberate omission" into "stale list".
        string fs02 = RepoPaths.Text(Fs02);
        string[] status = [.. EnumMembers(fs02, "DiagnosticStatus")];
        string[] severity = [.. EnumMembers(fs02, "DiagnosticSeverity")];

        status.Except(Enum.GetNames<FeatureStatus>(), StringComparer.Ordinal).ShouldBeEmpty();
        severity.Except(Enum.GetNames<WarningSeverity>(), StringComparer.Ordinal).ShouldBeEmpty();

        foreach (string omitted in Enum.GetNames<FeatureStatus>().Except(status, StringComparer.Ordinal))
        {
            fs02.ShouldContain(
                "." + omitted,
                customMessage: $"FeatureStatus.{omitted} is absent from §1's DiagnosticStatus and "
                    + "unmentioned in the paragraph that lists the deliberate omissions.");
        }

        foreach (string omitted in Enum.GetNames<WarningSeverity>().Except(severity, StringComparer.Ordinal))
        {
            fs02.ShouldContain(
                "." + omitted,
                customMessage: $"WarningSeverity.{omitted} is absent from §1's DiagnosticSeverity "
                    + "and unmentioned in the paragraph that lists the deliberate omissions.");
        }

        // Omitting a severity is only defensible while no row of the table carries it.
        WarningRow.Matches(fs02)
            .Select(static row => row.Groups["severity"].Value)
            .Distinct(StringComparer.Ordinal)
            .Except(severity.Select(static name => name.ToLowerInvariant()), StringComparer.Ordinal)
            .ShouldBeEmpty();
    }

    [Fact]
    public void FS02s_warning_templates_render_through_the_shipped_message_table()
    {
        // §1 consequence 2 rules that this module publishes these rows verbatim and a thin
        // adapter feeds them to Rendlio.Report's table. So the wording FS-02 prints has to be
        // wording that table can format: an unescaped brace is a FormatException at the decision
        // point, found by the operator rather than by CI. Every row is formatted here, W2110
        // included — its either/or is spelled with the braces doubled (a maintainer decision), which is what
        // made the exclusion this loop used to carry unnecessary.
        MatchCollection rows = WarningRow.Matches(RepoPaths.Text(Fs02));
        rows.Count.ShouldBe(NumberFormatWarnings.Rows.Count);

        List<WarningMessageDefinition> definitions = [];
        Dictionary<string, int> holes = new(StringComparer.Ordinal);
        foreach (Match row in rows)
        {
            string code = row.Groups["code"].Value;
            int number = int.Parse(code[1..], CultureInfo.InvariantCulture);
            (number is >= 2100 and <= 2199).ShouldBeTrue(code);

            definitions.Add(new WarningMessageDefinition(
                code,
                Positional(row.Groups["template"].Value, out int count)));
            holes[code] = count;
        }

        // Create throws on a duplicate or malformed code, so the range and uniqueness of FS-02's
        // sub-range are proved by construction.
        var table = WarningMessageTable.Create(definitions);

        foreach (Match row in rows)
        {
            string code = row.Groups["code"].Value;
            object?[] sentinels = [.. Enumerable.Range(0, holes[code]).Select(Sentinel)];
            int index = 0;
            string expected = Literalise(NamedPlaceholder.Replace(
                Unescape(row.Groups["template"].Value.Trim()),
                _ => Sentinel(index++)));

            Should.NotThrow(() => table.Format(code, sentinels), code).ShouldBe(expected, code);
        }
    }

    [Fact]
    public void A_prestringified_argument_would_lose_the_specifier_FS02_publishes()
    {
        // §1 consequence 3 rules that MessageArgs carries values, not strings, and gives a
        // concrete reason: string is not IFormattable, so W2104's 0x{lcid:X4} silently stops
        // zero-padding. It is the one argument in the seam that is a claim about runtime
        // behaviour rather than about a document, so it is worth executing rather than reading.
        string template = WarningRow.Matches(RepoPaths.Text(Fs02))
            .Single(static row => string.Equals(row.Groups["code"].Value, "W2104", StringComparison.Ordinal))
            .Groups["template"].Value.Trim();
        template.ShouldContain("0x{lcid:X4}");

        var table = WarningMessageTable.Create(
            [new WarningMessageDefinition("W2104", Positional(template, out _))]);

        table.Format("W2104", [0x0409, "en-US"]).ShouldContain("0x0409");
        table.Format("W2104", ["409", "en-US"]).ShouldContain("0x409");
    }

    [Fact]
    public void The_caching_rule_rests_on_FS09s_aggregation_still_capping_at_twenty()
    {
        // §5's caching-vs-diagnostics rule justifies report-once-per-cache-key by naming the
        // concrete harm of re-reporting: FS-09 aggregates (featureId, status) into a count with
        // up to 20 locations, so a per-cell re-report inflates a published number. The 20 is a
        // shipped constant, quoted in the FS.
        string fs02 = RepoPaths.Text(Fs02);

        fs02.ShouldContain($"count` with up to {ReportBuilder.MaxLocations} locations");
        fs02.ShouldContain("A cache **hit** re-reports nothing");
        fs02.ShouldContain("A cache **eviction** followed by a recompile re-reports nothing");
    }

    // ---- Seam 4: the [ENG] family, stated by exclusion ----

    [Fact]
    public void The_Scope_OUT_row_and_S4s_grammar_row_are_quantified_identically()
    {
        // The Scope row promised "detected, reported" for a family §4's grammar could not match,
        // so the catch-all sent it to W2101 → General instead. Both halves now have to say one
        // thing — same quantifier, same treatment, same boundary for what stays merely malformed
        // — or it is back on the tokenizer author to guess which statement wins.
        string scope = Line(Fs02, static line => line.StartsWith("| OUT |", StringComparison.Ordinal));
        string grammar = Line(Fs02, static line =>
            line.Contains("not matching any bracketed form above", StringComparison.Ordinal));

        string[] agreed = ["letters-only", "token dropped", "unsupported"];
        foreach (string term in agreed)
        {
            scope.ShouldContain(term);
            grammar.ShouldContain(term);
        }

        // Scope is a milestone summary and defers the code to §4, which has to actually name it.
        scope.ShouldContain("§4");
        grammar.ShouldContain("W2102");

        // The other half of the boundary: bracketed content that is not letters-only is merely
        // malformed. Both statements have to draw the line in the same place, or the tokenizer
        // author has to pick which document wins.
        scope.ShouldContain("malformed code");
        scope.ShouldContain("W2101 → General");
        RepoPaths.Text(Fs02).ShouldContain("Bracketed content that is not letters-only stays W2101 → General");
    }

    [Fact]
    public void FS02_names_no_feature_id_the_registry_does_not_carry()
    {
        // REG001 scans docs/**/*.md and fails the build on an id spec/features.yaml does not
        // carry. This is that rule scoped to the one document that lived with the gap longest —
        // §4's row named no id at all until it was registered — so a reintroduced dangling
        // reference fails naming FS-02 rather than the whole tree.
        string registry = RepoPaths.Text(Registry);
        List<string> unregistered =
        [
            .. FeatureIdReference.Matches(RepoPaths.Text(Fs02))
                .Select(static match => match.Value)
                .Distinct(StringComparer.Ordinal)
                .Where(id => !registry.Contains(id + ",", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        unregistered.ShouldBeEmpty();
    }

    [Fact]
    public void Every_id_FS02s_Fixtures_table_names_for_a_landed_fixture_is_linked_to_it()
    {
        // REG006 fires when a fixture directory is listed by NO registry entry, and that is the only
        // thing standing between spec/features.yaml and a silently lost `fixtures:` link. It is not
        // enough for a fixture more than one id evidences: drop NUM/cjk-era-detect from two of its
        // three ids and the directory is still listed by the third, so the gate stays green while
        // two ids stop pointing at the file that evidences them — and RUBRIC §8's gate-2 criterion
        // reads the registry to know which files must report unsupported content. That failure is
        // not hypothetical: main carries a commit whose subject is "the rebase reverted a
        // features.yaml link", and this branch's own rebase had to resolve that same conflict by
        // hand. So FS-02's Fixtures table is read as the claim and the registry has to honour it,
        // per id rather than per directory.
        //
        // Scoped to fixtures that exist on disk, because the table also names fixtures a later
        // child owes (NUM/scientific, NUM/hash-fill, …) and for those the row is a plan rather than
        // a statement about this tree. REG003 covers the converse — a registry row naming a
        // directory that is not there.
        string registry = RepoPaths.Text(Registry);
        int pairs = 0;

        foreach (Match row in FixtureRow.Matches(RepoPaths.Text(Fs02)))
        {
            string fixture = row.Groups["fixture"].Value;
            if (!Directory.Exists(RepoPaths.Fixture(fixture)))
            {
                continue;
            }

            foreach (Match id in FeatureIdReference.Matches(row.Groups["ids"].Value))
            {
                pairs++;
                ListedFixtures(registry, id.Value).ShouldContain(
                    fixture,
                    customMessage: $"FS-02's Fixtures table names {id.Value} for the committed "
                        + $"fixture {fixture}, and that id's `fixtures:` list in "
                        + $"{Registry} does not carry it.");
            }
        }

        // Non-vacuity, and a shrink guard: fourteen (id, fixture) pairs are landed today and the
        // count only grows as the fixtures the table already names arrive. A FixtureRow that
        // stopped matching — or a table row that lost its ids — would otherwise assert nothing.
        pairs.ShouldBeGreaterThanOrEqualTo(14, "FS-02's Fixtures table rows whose fixture exists.");
    }

    [Fact]
    public void S4s_row_reports_against_one_registered_id_named_at_every_site()
    {
        // The row's id was decided by this reconciliation but could not be spelled until it was
        // registered, so §4, §1's index, §1 consequence 1, §Feature-registry-entries and the
        // Fixtures table each deferred it behind a placeholder. Registering it retired the
        // placeholders; what has to hold now is that those sites name ONE id and the registry
        // carries it. §1's index is the authority — it is what "the adapter looks up, it never
        // derives" — so the other four are read against it, and a rename that misses one site
        // leaves a reference §1 cannot answer.
        string fs02 = RepoPaths.Text(Fs02);
        string id = DiagnosticKindMember.Matches(fs02)
            .Single(static member => string.Equals(
                member.Groups["member"].Value, "UnrecognisedBracketedModifier", StringComparison.Ordinal))
            .Groups["id"].Value.Trim();

        FeatureIdReference.Match(id).Value.ShouldBe(
            id,
            customMessage: $"§1's index carries '{id}' in the id column of "
                + "DiagnosticKind.UnrecognisedBracketedModifier, which is not a bare feature id.");
        RepoPaths.Text(Registry).ShouldContain(id + ",");

        Line(Fs02, line => line.Contains("not matching any bracketed form above", StringComparison.Ordinal))
            .ShouldContain(id);
        Line(Fs02, line => line.StartsWith("This row reports against", StringComparison.Ordinal))
            .ShouldContain(id);
        Line(Fs02, line => line.Contains("across four ids (", StringComparison.Ordinal))
            .ShouldContain(id);
        Line(Fs02, line => line.StartsWith("| NUM/cjk-era-detect |", StringComparison.Ordinal))
            .ShouldContain(id);

        // The registry table's row for it, milestone-annotated exactly as F-NUM-thai-calendar is:
        // detected and reported from M1, never rendered (REG009 reads the leading token).
        Line(Fs02, line => line.StartsWith($"| {id} |", StringComparison.Ordinal))
            .ShouldContain("OUT (detected+reported)");

        // And nowhere still defers it. This is the check the retired count facts approximated:
        // they compared FS-02's own tally of deferral sites against the sites themselves, which
        // only had to agree while the deferral existed.
        List<string> deferring =
        [
            .. RepoPaths.Lines(Fs02).Index()
                .Where(static entry => DeferredIdSite.IsMatch(entry.Item))
                .Select(static entry => $"{Fs02}:{entry.Index + 1}"),
        ];
        deferring.ShouldBeEmpty();
    }

    [Fact]
    public void S4s_id_is_reachable_as_the_generated_constant_the_adapter_must_reference()
    {
        // The registry gates chain FS-02 → spec/features.yaml (REG001/REG007/REG009) →
        // Features.g.cs (`gen-features check`), which pins the id STRING at every hop and the C#
        // constant NAME at none — yet the name is what the FS-03 report adapter has to type,
        // because §1 consequence 1 makes RENDLIO003 refuse a string literal at the call site.
        // Renaming the yaml id regenerates cleanly and leaves every gate green while
        // F_NUM_LangModifier ceases to exist and the shipped compatibility report starts
        // publishing a different id under the same §4 rule. Naming the constant here is the
        // compile-time half of that guard; reading the id back out of §1's index — the surface
        // "the adapter looks up, it never derives" — is the other half.
        const string id = Features.F_NUM_LangModifier;

        id.ShouldBe("F-NUM-lang-modifier");
        Features.IsRegistered(id).ShouldBeTrue();

        // OUT, not a milestone that renders: §4 detects and reports the token, never draws it.
        Features.MilestoneOf(id).ShouldBe("OUT");

        DiagnosticKindMember.Matches(RepoPaths.Text(Fs02))
            .Single(static member => string.Equals(
                member.Groups["member"].Value, "UnrecognisedBracketedModifier", StringComparison.Ordinal))
            .Groups["id"].Value.Trim()
            .ShouldBe(id);
    }

    [Fact]
    public void No_FS_module_still_carries_this_reconciliations_deferral_marker()
    {
        // RE-124 stamped the registering WI's marker on all six sites that deferred §4's id and
        // verified the marked set and the deferring set were the same six, which is what made
        // `grep -rn bdf52a17 docs/FS/` a complete completion check rather than an approximate
        // one. Registering the id retired all six. The marker is a deliberate in-flight
        // mechanism a later reconciliation may reuse for its own deferral, so this pins the one
        // that is finished rather than banning the convention — and it guards a direction the
        // prose check above cannot see, an FS-02 restored wholesale by a bad merge.
        List<string> marked =
        [
            .. Directory.EnumerateFiles(RepoPaths.File(FsDirectory), "*.md")
                .Where(static path => File.ReadAllText(path).Contains(RetiredMarker, StringComparison.Ordinal))
                .Select(static path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

        marked.ShouldBeEmpty();
    }

    // ---- Seam 5: §16 accounts for every id in 0–58 ----

    [Fact]
    public void S16_accounts_for_every_built_in_id_in_0_to_58_exactly_once()
    {
        // §16 calls itself "the complete index for the id space 0–58" and says no other document
        // enumerates the set. Two fixtures assert "every id 0–49 renders per §16", and what makes
        // them writable is that this is a partition, so it has to be one: no gaps, no id in two
        // buckets. Since RE-777 there are exactly TWO buckets rather than three — an id is printed
        // in the table or aliased onto one that is — and the third, "no pinned code in this FS",
        // is gone because 41–44 are pinned. A reader who finds a third has found a regression.
        string fs02 = RepoPaths.Text(Fs02);
        string section = Section(fs02, "## 16. ", "## 17. ");

        int[] printed =
        [
            .. BuiltInPair.Matches(section)
                .Select(static match => int.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture)),
        ];
        printed.Distinct().Count().ShouldBe(printed.Length);
        section.ShouldContain($"**{printed.Length.ToString(CultureInfo.InvariantCulture)} ids printed below**");

        // The reserved ranges are still declared in one sentence, and §16.2's table then says what
        // each resolves as. Both are read: the sentence bounds the block, the table partitions it,
        // and a range in one but not the other is exactly the drift this test exists for.
        Match reserved = ReservedBlocks.Match(section);
        reserved.Success.ShouldBeTrue("§16.2 no longer declares its reserved ranges in one sentence");
        List<int> declared = [.. Range(reserved, "a1", "a2"), .. Range(reserved, "b1", "b2")];

        List<int> aliased = [];
        foreach (Match row in AliasRow.Matches(section))
        {
            int alias = int.Parse(row.Groups["alias"].Value, CultureInfo.InvariantCulture);

            // Every alias target is itself a printed id. An alias onto an unprinted id would leave
            // the reserved arm resolving to nothing, which is the failure the compositional
            // encoding replaced two hard-coded fallback strings to make impossible.
            printed.ShouldContain(alias, $"§16.2 aliases onto id {alias}, which §16 does not print");
            aliased.AddRange(Ids(row.Groups["ids"].Value));
        }

        aliased.Order().ShouldBe(
            declared.Order(),
            "§16.2's alias table and its reserved-range sentence describe different id sets");

        List<int> accounted = [.. printed, .. aliased];
        accounted.Distinct().Count().ShouldBe(accounted.Count);
        accounted.Order().ShouldBe(Enumerable.Range(0, 59));

        // The alias arm still ships a documented fallback and still reports it, and OPEN-12 — now
        // narrowed to the ECMA-376 cross-check rather than the codes themselves — stays visible.
        section.ShouldContain("emits W2103 once per id, and reports `approximated`");
        section.ShouldContain("OPEN-12");

        // W2103's row must no longer claim 41–44: those four are pinned, so a row still naming
        // them describes a warning the engine cannot raise.
        WarningRow.Matches(fs02)
            .Single(static row => string.Equals(row.Groups["code"].Value, "W2103", StringComparison.Ordinal))
            .Groups["when"].Value.ShouldNotContain("41–44");
    }

    [Fact]
    public void S16_3_counts_the_consequences_it_then_lists()
    {
        // §16.3 states the length of its own bullet list, and both the word and the list are
        // prose, so nothing in the tree could tell they had come apart. They had: RE-777 shipped
        // "Four things follow" over five bullets and five review passes read past it — the only
        // cardinal in that branch that was wrong, in the subsection the branch existed to author.
        // Every other count in §16 is already pinned (the 36 printed ids by
        // `S16_accounts_for_every_built_in_id_in_0_to_58_exactly_once`, the thirteen
        // machine-composed ids by `BuiltInFormatCodesTests`), which is why this one survived.
        string[] lines = RepoPaths.Lines(Fs02);

        // Read before it is used: a second copy of the lead-in is one that can go stale while this
        // test keeps reading the other, which is the defect `OPEN_15_counts_the_same_list_in_all_
        // four_places` exists for on the other side of the same file.
        lines.Count(line => ConsequenceLeadIn.IsMatch(line)).ShouldBe(
            1,
            $"{Fs02} must state the length of §16.3's list exactly once.");

        int leadIn = Array.FindIndex(lines, line => ConsequenceLeadIn.IsMatch(line));
        int claimed = CountedWord(lines[leadIn], ConsequenceLeadIn.ToString());

        // The list is the items of the one markdown list that follows the lead-in — see
        // `BulletsAfter` for what ends it, which is the part a blank line gets wrong.
        int listed = BulletsAfter(lines, leadIn);

        listed.ShouldBe(
            claimed,
            $"§16.3 promises {NumberWord(claimed)} things and then lists "
                + $"{listed.ToString(CultureInfo.InvariantCulture)}. Fix the word or the list — "
                + "the FS text IS the requirement, and a miscounted list is the one defect in a "
                + "normative section that a green suite used to say nothing about.");
    }

    /// <summary>
    /// How many items the one markdown list following <paramref name="leadIn"/> holds.
    /// </summary>
    /// <param name="lines">The document's lines.</param>
    /// <param name="leadIn">Index of the line that states the list's length.</param>
    /// <returns>The number of <c>- </c> items in that list.</returns>
    /// <remarks>
    /// A blank line does <b>not</b> end the walk, and that is the whole point of spelling this out
    /// rather than composing it from <c>TakeWhile</c>: CommonMark ends a list at the first block
    /// that is neither an item nor an item's continuation, and a blank line is neither — it makes
    /// the list <em>loose</em>, and the next <c>- </c> is still the list's next item. A walk that
    /// stopped there would compare the word against the list's tight prefix, so a sixth bullet
    /// added with one blank line before it read as no sixth bullet at all and this guard stayed
    /// green over a miscounted list. Measured on §16.3 itself before it was fixed.
    /// What ends the walk is the first line that is neither an item, a two-space continuation nor
    /// blank — §16.3's closing paragraph today, and a heading otherwise, so the walk cannot run on
    /// into §17's own bullets.
    /// </remarks>
    private static int BulletsAfter(string[] lines, int leadIn)
    {
        int bullets = 0;
        for (int index = leadIn + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                bullets++;
            }
            else if (line.Length != 0 && !line.StartsWith("  ", StringComparison.Ordinal))
            {
                break;
            }
        }

        return bullets;
    }

    [Fact]
    public void S16_quotes_the_registry_title_for_F_NUM_builtin_verbatim()
    {
        // §16's first consequence rests on the registry title still covering 0–58, and it quotes
        // the title to make that checkable. A retitled row would leave §16 arguing from wording
        // that no longer exists anywhere.
        string title = Regex.Match(
            RepoPaths.Text(Registry),
            @"id: F-NUM-builtin,\s*area: NUM,\s*title: ""(?<title>[^""]+)""",
            RegexOptions.None).Groups["title"].Value;

        title.ShouldNotBeEmpty();
        RepoPaths.Text(Fs02).ShouldContain($"(\"{title}\")");
    }

    [Fact]
    public void The_two_new_open_rows_carry_a_discovery_task_and_the_register_is_contiguous()
    {
        // Anything genuinely unpinned becomes an OPEN-n row with a discovery task and a shipping
        // fallback, never an inference. A row with an empty task cell is a decision quietly
        // parked; contiguity is what stops the next writer reusing a number.
        MatchCollection rows = OpenRow.Matches(RepoPaths.Text(Fs02));
        int[] numbers =
        [
            .. rows.Select(static row => int.Parse(row.Groups["number"].Value, CultureInfo.InvariantCulture)).Order(),
        ];

        numbers.ShouldBe(Enumerable.Range(1, numbers.Length));
        numbers.ShouldContain(11);
        numbers.ShouldContain(12);

        foreach (Match row in rows)
        {
            row.Groups["question"].Value.Trim().ShouldNotBeEmpty();
            row.Groups["task"].Value.Trim().ShouldNotBeEmpty();
        }

        // Both new rows say what ships while they stay open, which is what keeps a gap from
        // reading as a blocked feature. OPEN-11 still ships a fallback; OPEN-12 no longer does —
        // RE-777 pinned 41–44 from the oracle, so what it now has to state is the shipped answer,
        // and the row is narrowed to the ECMA-376 cross-check that was never available.
        Row(rows, "11").ShouldContain("documented fallback");
        Row(rows, "12").ShouldContain("Transcribed and shipped");
    }

    [Fact]
    public void OPEN_15_counts_the_same_list_in_all_four_places()
    {
        // OPEN-15 is a list of rejections that grows every time a child meets another degenerate
        // code, and the row states its length four times: the lead, the two halves of the lead's
        // split, and the closing "the probe covered none of these n". A count that moves in one
        // place only leaves the row telling a reader that a different number of things is
        // unmeasured than it enumerates — and nothing else in the tree can notice, because the
        // list is prose.
        string row = Row(OpenRow.Matches(RepoPaths.Text(Fs02)), "15");

        int lead = CountedWord(row, @"\*\*(?<count>[A-Za-z]+) degenerate token combinations");
        int oneSlot = CountedWord(row, @"(?<count>[A-Za-z]+) of them a shape the");
        int wrongAlgorithm = CountedWord(row, @"and (?<count>[A-Za-z]+) a token whose only algorithm");

        (oneSlot + wrongAlgorithm).ShouldBe(
            lead,
            customMessage: $"OPEN-15 says it carries {NumberWord(lead)} constructs and then splits "
                + $"them {NumberWord(oneSlot)} + {NumberWord(wrongAlgorithm)}.");
        CountedWord(row, @"All (?<count>[A-Za-z]+) are implemented as W2101").ShouldBe(lead);
        CountedWord(row, @"probed none of these (?<count>[A-Za-z]+)").ShouldBe(lead);
    }

    [Fact]
    public void The_open_rows_pinned_to_a_test_class_are_cited_from_that_class_and_no_other()
    {
        // The hazard this register has already been through three times. `main` takes the next free
        // OPEN number while a branch holds two of its own, so every citation on the branch shifts by
        // one — and a citation that misses the shift does not dangle, it lands on somebody else's
        // row and reads as deliberate, which is strictly worse than a broken link.
        // The_two_new_open_rows_… above cannot see it: that test asserts the register's *shape* —
        // contiguous, every row with a question and a task — and never whether a citation points at
        // the row it means.
        //
        // The rows are their own oracle. Four of the twenty-six name the suite that pins the
        // reading they ship, in a "the pinned sites are …" or "re-point … at it" clause, so a
        // citation of one of those four from a different suite is provably stale. Rows that name no
        // suite — OPEN-2's tie rule, OPEN-15's rejection list, §7's OPEN-16/17/18 — are citable from
        // anywhere and are deliberately left alone.
        // Whole lines rather than OpenRow's cells, and the reason is load-bearing: OPEN-22's
        // question writes the magnitude bound as `|v|`, so a cell regex bounded by `[^|]*` stops
        // there and never reaches the "the pinned sites are …" clause at the end of its task. Read
        // that way the map would silently hold two rows instead of three, and the sweep below would
        // stop being able to see a citation of OPEN-22 at all — which is the one it exists for. Each
        // row is a single markdown line, so a line is the safe unit.
        Dictionary<string, string> pinned = [];
        foreach (string line in RepoPaths.Lines(Fs02))
        {
            Match row = OpenLine.Match(line);
            Match named = PinnedTestClass.Match(line);
            if (row.Success && named.Success)
            {
                pinned.Add(row.Groups["number"].Value, named.Groups["class"].Value);
            }
        }

        // Read before anything is compared against it: a map that found nothing would make the
        // sweep below pass vacuously, which is the one failure this test cannot afford.
        pinned.Count.ShouldBe(5);
        pinned["6"].ShouldBe(nameof(TextSectionTests));
        pinned["22"].ShouldBe(nameof(ElapsedRenderingTests));
        pinned["23"].ShouldBe(nameof(FractionSectionRenderingTests));
        pinned["24"].ShouldBe(nameof(FractionSectionRenderingTests));
        pinned["27"].ShouldBe(nameof(RegionalCompositionTests));

        // Forward: both of §9's rows are cited from every site their own task names.
        RepoPaths.Text(FractionTests).ShouldContain("OPEN-23");
        RepoPaths.Text(FractionTests).ShouldContain("OPEN-24");
        RepoPaths.Text(FractionReadme).ShouldContain("OPEN-23");

        // …and OPEN-6's two, the same way. The row names the suite because a fixture case for an
        // unpinned ordering would read as a measured expectation, which is a claim the fixture's own
        // README makes too — so both sites have to keep citing the row that licenses it.
        RepoPaths.Text(TextTests).ShouldContain("OPEN-6");
        RepoPaths.Text(TextAtReadme).ShouldContain("OPEN-6");

        // …and OPEN-24 names one test *method*, which nothing else in the tree would notice being
        // renamed out from under it. `nameof` is what makes the rename a compile error here.
        string twentyFour = RepoPaths.Lines(Fs02).Single(
            static line => line.StartsWith("| OPEN-24 |", StringComparison.Ordinal));
        PinnedTestClass.Match(twentyFour).Groups["member"].Value.TrimStart('.').ShouldBe(
            nameof(FractionSectionRenderingTests
                .A_zero_denominator_placeholder_pads_on_the_left_so_the_number_survives));

        // The converse, which is the half that catches a renumber miss. Scoped to §8's and §9's own
        // two suites: a row may legitimately have a second suite covering its seams — OPEN-22 has
        // ElapsedRenderingBoundaryTests beside the one it names — so this asks only that the files
        // this section owns cite no row pinned somewhere else.
        foreach (string site in (string[])[FractionTests, ScientificTests])
        {
            string suite = Path.GetFileNameWithoutExtension(site);
            foreach (Match citation in OpenCitation.Matches(RepoPaths.Text(site)))
            {
                string number = citation.Groups["number"].Value;
                if (pinned.TryGetValue(number, out string? owner))
                {
                    owner.ShouldBe(
                        suite,
                        $"{suite} cites OPEN-{number}, which FS-02 pins to {owner}");
                }
            }
        }
    }

    [Fact]
    public void Every_qualified_citation_outside_the_FS_tree_names_a_row_the_register_has()
    {
        // The other half of the renumber hazard the test above is written against, and the half
        // that has actually shipped. That one asks whether a citation reaches the *right* row among
        // FS-02's own; this asks whether it reaches one at all. `regional-profile.v1.schema.json`
        // kept a drafting id — `OPEN-38` — through a renumber whose sed covered `src tests spec`
        // and not `schemas`, and an OPEN number is not repo-wide unique: FS-01 and FS-03 both have
        // a live OPEN-38, so it resolved to an unrelated row rather than dangling, which is the
        // worse failure. That file is published under an `$id` a user is sent to.
        //
        // Only *qualified* citations are read — `FS-02` and then the number. An unqualified
        // `OPEN-n` in a file this module owns can still mean another register's row
        // (`BuiltInFormatCodes` cites FS-01 OPEN-37 that way), so the qualifier is what makes
        // FS-02's table the right oracle for the number that follows it.
        HashSet<string> register =
        [
            .. RepoPaths.Lines(Fs02)
                .Select(static line => CitableOpenRow.Match(line))
                .Where(static row => row.Success)
                .Select(static row => row.Groups["number"].Value),
        ];

        // Read before anything is compared against it: an empty or over-permissive register admits
        // every citation, which is the one way this sweep could pass while blind. Contiguity is the
        // durable form of that guard — asserting that `38` is *absent* would state a fact about
        // FS-02's future and red the day the register legitimately reaches a 38th row.
        register.Count.ShouldBeGreaterThan(20);
        register.ShouldContain("27");
        register
            .Select(static number => int.Parse(number, CultureInfo.InvariantCulture))
            .Max()
            .ShouldBe(register.Count);

        foreach (string root in QualifiedCitationRoots)
        {
            int cited = 0;
            foreach (string document in RepoPaths.Documents(root))
            {
                foreach (Match citation in QualifiedOpenCitation.Matches(RepoPaths.Text(document)))
                {
                    cited++;
                    string number = citation.Groups["number"].Value;
                    register.ShouldContain(
                        number,
                        $"{document} cites FS-02 OPEN-{number}, which FS-02's Open-decisions "
                            + "table has no row for");
                }
            }

            // Per root rather than over the total: a root that moves or is renamed would otherwise
            // leave this sweeping nothing while the other two keep it green.
            cited.ShouldBeGreaterThan(
                0,
                $"{root} makes no qualified FS-02 OPEN citation — either the root moved or the "
                    + "citation form changed, and this sweep is passing over nothing");
        }
    }

    // ---- helpers ----

    private static Dictionary<string, Match> LimitRows()
    {
        string section = Section(RepoPaths.Text(Fs12), "| Limit | Env override |", "## 6. ");
        return LimitRow.Matches(section)
            .Where(static row => !row.Groups["limit"].Value.Contains("---", StringComparison.Ordinal))
            .ToDictionary(static row => row.Groups["limit"].Value.Trim(), static row => row, StringComparer.Ordinal);
    }

    private static IEnumerable<string> CarrierRows() =>
        Section(RepoPaths.Text(Fs02), "| Diagnostic | Carrier | Reported |", "## 6. ")
            .Split('\n')
            .Where(static line => line.StartsWith("| W2", StringComparison.Ordinal));

    private static string[] EnumMembers(string document, string name) =>
        Regex.Match(
                document,
                "public enum " + name + @" \{(?<members>[^}]*)\}",
                RegexOptions.None)
            .Groups["members"].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IEnumerable<int> Range(Match match, string from, string to)
    {
        int first = int.Parse(match.Groups[from].Value, CultureInfo.InvariantCulture);
        int last = int.Parse(match.Groups[to].Value, CultureInfo.InvariantCulture);
        return Enumerable.Range(first, last - first + 1);
    }

    /// <summary>
    /// One cell of §16.2's alias table read as the ids it names — a comma-separated list of single
    /// ids and en-dash ranges, which is the form the section states its reserved groups in.
    /// </summary>
    /// <param name="cell">The cell text, e.g. <c>27–31, 36, 50–58</c>.</param>
    /// <returns>Every id the cell names.</returns>
    private static IEnumerable<int> Ids(string cell)
    {
        foreach (string part in cell.Split(',', StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split('–');
            int first = int.Parse(ends[0], CultureInfo.InvariantCulture);
            int last = int.Parse(ends[^1], CultureInfo.InvariantCulture);

            for (int id = first; id <= last; id++)
            {
                yield return id;
            }
        }
    }

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    private static IReadOnlyList<string> ListedFixtures(string registry, string id)
    {
        Match row = Regex.Match(
            registry,
            @"^\s*-\s*\{\s*id:\s*" + Regex.Escape(id) + @"\s*,(?<body>[^}]*)\}",
            RegexOptions.Multiline);
        row.Success.ShouldBeTrue(customMessage: $"{Registry} carries no row for '{id}'.");

        // A row with no `fixtures:` key at all lists none — REG002 is what decides whether that is
        // allowed for the row's milestone, not this helper.
        Match fixtures = Regex.Match(
            row.Groups["body"].Value,
            @"fixtures:\s*\[(?<list>[^\]]*)\]",
            RegexOptions.None);

        return fixtures.Success
            ? [.. fixtures.Groups["list"].Value.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)]
            : [];
    }

    private static string Line(string relative, Func<string, bool> predicate) =>
        RepoPaths.Lines(relative).Single(predicate);

    private static string Row(MatchCollection rows, string number) =>
        rows.Single(row => string.Equals(row.Groups["number"].Value, number, StringComparison.Ordinal)).Value;

    private static int CountedWord(string document, string pattern) =>
        NumberWords[Regex.Match(document, pattern, RegexOptions.None)
            .Groups["count"].Value];

    private static string NumberWord(int value) =>
        NumberWords.Single(pair => pair.Value == value).Key;

    /// <summary>
    /// A published template as a composite format string: markdown's escaped pipes unescaped,
    /// named holes numbered left to right, format specifiers preserved. Dropping the specifier is
    /// the very bug §1 consequence 3 rules against, so the conversion must not commit it.
    /// </summary>
    private static string Positional(string template, out int holes)
    {
        int count = 0;
        string rendered = NamedPlaceholder.Replace(
            Unescape(template.Trim()),
            match => "{" + count++ + match.Groups["spec"].Value + "}");
        holes = count;
        return rendered;
    }

    /// <summary>Markdown cell escaping removed: <c>\|</c> is a literal pipe, not a cell break.</summary>
    private static string Unescape(string cell) => cell.Replace("\\|", "|", StringComparison.Ordinal);

    /// <summary>
    /// What <see cref="string.Format(IFormatProvider, string, object?[])"/> does to a doubled brace:
    /// <c>{{</c> and <c>}}</c> each print one. W2110 is the row that needs it — FS-02 spells its
    /// either/or <c>[$-{{F800\|F400}}]</c> so the braces reach the operator as text rather than as a
    /// hole. Applied after the holes have become sentinels, so every brace still standing is an
    /// escape and not a placeholder.
    /// </summary>
    private static string Literalise(string rendered) =>
        rendered.Replace("{{", "{", StringComparison.Ordinal)
            .Replace("}}", "}", StringComparison.Ordinal);

    private static string Sentinel(int index) =>
        "<<" + index.ToString(CultureInfo.InvariantCulture) + ">>";
}
