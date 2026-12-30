using System.Text;
using System.Text.RegularExpressions;

namespace Rendlio.Ir.Tests;

/// <summary>
/// FS-07's cross-front claims, checked against the fronts they name (RE-661).
/// <para>
/// FS-07 is the one module whose subject — IR → bytes — is owned end to end by nobody else, so
/// almost every rule it states is stated <em>about</em> another front: a flag FS-10 publishes, a
/// value set FS-08 admits, a handoff FS-06 makes, a write site FS-12 owns, an accessor
/// <c>Rendlio.Text</c> exposes. RE-661 found nine such claims naming a flag, a seam or an owner
/// that did not exist, and fixed or filed each. Nothing in the build stops them going stale the
/// same way again: they are Markdown pointing at Markdown and at code, and the emitters they
/// bind do not exist yet, so no compiler and no fixture would notice.
/// </para>
/// <para>
/// These tests are that noticing. Each one re-runs the census RE-661 ran by hand, so the failure
/// mode they catch is not "the prose was edited" but "FS-07 and the thing it quotes now
/// disagree" — a flag renamed in FS-10 §2, a fourth cap admitted by FS-08 §3.1, an accessor
/// renamed in <c>FontResolver</c>, an <c>OPEN-n</c> row added without an owner. Modelled on
/// <see cref="EmitterFixtureInputTests"/>, which owns the other half of FS-07 that is checkable
/// before an emitter exists, and on <c>Fs12OpenDecisionTests</c>, which does this job for FS-12's
/// own register.
/// </para>
/// </summary>
public sealed class Fs07CrossFrontTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";
    private const string Fs08 = "docs/FS/FS-08-layout-ir.md";
    private const string Fs09 = "docs/FS/FS-09-compat-report.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";

    /// <summary>
    /// The fixture FS-07 §6 names as the one that has carried the op since before any row of
    /// its table was reachable.
    /// </summary>
    private const string ZOrderStandard = "IR/zorder-standard/expected.ir.json";

    /// <summary>
    /// The shipped seam whose XML doc comments state two of FS-07's rules to a consumer's
    /// IntelliSense: <c>PdfProfile</c>'s selector and <c>PdfDocMeta.Title</c>'s null contract.
    /// </summary>
    private const string PdfEmitter = "src/Rendlio.Render.Pdf/IPdfEmitter.cs";

    /// <summary>
    /// A second shipped seam that states this rule: the engine option record whose <c>Title</c>
    /// remarks say what the request does <em>not</em> answer, and which cites the two open rows
    /// the answer is split across.
    /// </summary>
    private const string EngineOptions = "src/Rendlio.Engine/ConvertOptions.cs";

    /// <summary>The directory a shipped doc comment lives in — everything the package compiles.</summary>
    private const string ShippedSource = "src";

    /// <summary>
    /// The decision record FS-07 §2's review checkpoint and its OPEN-1 row both send a reader to,
    /// by the identifier "an ADR-001 addendum".
    /// </summary>
    private const string Adr001 = "docs/adr/001-pdf-emitter-pdfsharp.md";

    /// <summary>A section of ADR-001's addendum as FS-07 cites one: <c>§A.6</c>.</summary>
    private static readonly Regex AddendumAnchor = new(@"§(?<section>A\.[0-9]+)");

    /// <summary>A numbered instruction of the addendum's §A.6, each of which opens in bold.</summary>
    private static readonly Regex InstructionItem = new(@"^[0-9]+\. \*\*", RegexOptions.Multiline);

    /// <summary>Small cardinals as FS-07 spells one in prose rather than in digits.</summary>
    private static readonly string[] Cardinals =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    /// <summary>A long option as it is written in prose: <c>--format</c>, <c>--png-pattern</c>.</summary>
    private static readonly Regex Flag = new(@"--[a-z][a-z0-9-]*");

    /// <summary>A row of FS-10 §2's option tables: the flag is the first cell, backticked.</summary>
    private static readonly Regex OptionRow = new(
        @"^\|\s*`(?<flag>--[a-z][a-z0-9-]*)`", RegexOptions.Multiline);

    /// <summary>A row of FS-07's Open-decisions table: <c>| OPEN-n | decision | owner | state | task |</c>.</summary>
    private static readonly Regex OpenRow = new(
        @"^\|\s*(?<id>OPEN-(?<number>[0-9]+))\s*\|(?<decision>[^|]*)\|(?<owner>[^|]*)\|(?<state>[^|]*)\|(?<task>.*)\|\s*$",
        RegexOptions.Multiline);

    /// <summary>A tracked item id as FS-07 cites one.</summary>
    private static readonly Regex FiledId = new(@"RE-[0-9]{3,}");

    /// <summary>
    /// FS-10 §2's condition for omitting the Title, taken off its own row rather than restated:
    /// <c>Omitted when the input is stdin and no `--title` is given</c>, up to the semicolon that
    /// hands the rest of the row to FS-07 OPEN-4.
    /// </summary>
    private static readonly Regex StdinClause = new(@"Omitted when[^;.|]*");

    /// <summary>A path segment under a project's build output, which the source census skips.</summary>
    private static readonly Regex BuildOutput = new(@"/(bin|obj)/");

    /// <summary>
    /// The flag names RE-661 retired from FS-07 that are still retired. They stay in the text — a
    /// name is retired visibly or it comes back — but only inside a sentence that says so.
    /// </summary>
    /// <remarks>
    /// RE-661 retired two; one of them came back. <c>--title</c> was retired because FS-10 §2 had
    /// no such row, and RE-666 added it — so FS-07 §9 now records that it landed and the flag is
    /// carried by <see cref="PublishedOptions"/> like any other. Leaving it here would have been
    /// the mirror image of the defect this class exists to catch: the census excluded it twice over
    /// (published <em>and</em> retired) and had quietly stopped testing anything about it.
    /// <c>--pdf-profile</c> is the one that stayed retired, and it is what keeps the theory firing.
    /// </remarks>
    private static readonly string[] RetiredFlags = ["--pdf-profile"];

    /// <summary>What a line naming a retired flag has to carry to be the sentence retiring it.</summary>
    private static readonly string[] RetirementMarkers =
    [
        "retired",
        "no such option",
        "never existed",
        "exists on no FS-10 surface",
        "RE-762",
    ];

    /// <summary>
    /// The state vocabulary FS-07's Open table declares above itself. A row whose state is none of
    /// these is a row whose reader has to guess whether a child may act on it.
    /// </summary>
    /// <remarks>
    /// <c>Resolved</c> joined the other three when OPEN-1 got its answer: a row whose question has
    /// been settled is not <c>Open</c>, and reusing one of the other three for it would tell a
    /// child to wait for evidence that already exists. The list is no longer only this array —
    /// <see cref="Every_open_decision_names_an_owner_and_a_state_from_the_declared_vocabulary"/>
    /// also holds the section's own legend to it, so the two cannot drift apart the way a
    /// hard-coded vocabulary and the prose above it otherwise do. FS-12's register is held the
    /// same way, and its legend is where the <c>resolved</c> spelling comes from.
    /// </remarks>
    private static readonly string[] DeclaredStates = ["Open", "Provisional", "Dormant", "Resolved"];

    /// <summary>FS-10 §2's <c>--format</c> values, which §7 maps onto the §1 profile enum.</summary>
    private static readonly string[] FormatValues = ["pdf", "pdfa", "png"];

    /// <summary>
    /// The <c>PdfProfile</c> members FS-07 §1 declares, longest first so that a scan for the
    /// nearest one cannot stop on a prefix of a longer name.
    /// </summary>
    private static readonly string[] ProfileNames = ["PdfA2b", "Pdf17"];

    /// <summary>The cap set FS-08 §3.1 admits and <c>Rendlio.Ir</c> ships, in declaration order.</summary>
    private static readonly string[] Caps = ["Butt", "Round", "Square"];

    /// <summary>The join set FS-08 §3.1 admits and <c>Rendlio.Ir</c> ships, in declaration order.</summary>
    private static readonly string[] Joins = ["Miter", "Round", "Bevel"];

    /// <summary>
    /// Every shipped seam this file bounds a Title-rule assertion to. FS-07's record of what this
    /// reconciliation touched has to name each of them: a surface that moves with the rule and is
    /// not on that record is a surface the next contributor to edit it moves alone.
    /// </summary>
    private static readonly string[] TitleSeams = [PdfEmitter, EngineOptions];

    /// <summary>The two emitter projects FS-07 §11 keeps free of a <c>Rendlio.Text</c> reference.</summary>
    private static readonly string[] EmitterProjects =
    [
        "src/Rendlio.Render.Png/Rendlio.Render.Png.csproj",
        "src/Rendlio.Render.Pdf/Rendlio.Render.Pdf.csproj",
    ];

    [Fact]
    public void FS07_names_no_CLI_flag_beyond_the_ones_FS10_publishes_and_the_one_it_retires()
    {
        // RE-661 items 1 and 2. FS-07 owns IR → bytes and no CLI surface, so every flag it names
        // is a deferral to FS-10 §2 — and a flag that is in neither FS-10's table nor FS-07's own
        // retirement sentences is the exact defect this WI existed to remove: `--pdf-profile`
        // was written here, owned nowhere, and read as real for as long as it stood.
        IReadOnlyCollection<string> published = PublishedOptions();
        Assert.Contains("--format", published);
        Assert.True(published.Count >= 15, $"FS-10 §2 parsed as {published.Count} options — the table moved.");

        string[] named = [.. Flag.Matches(Doc(Fs07)).Select(match => match.Value).Distinct().Order(StringComparer.Ordinal)];
        Assert.NotEmpty(named);

        string[] unaccounted = [.. named.Where(flag => !published.Contains(flag) && !RetiredFlags.Contains(flag))];

        Assert.True(
            unaccounted.Length == 0,
            $"FS-07 names {string.Join(", ", unaccounted)}, which FS-10 §2 does not publish. "
            + "FS-07 names no flag of its own — either FS-10 §2 grows the row or FS-07 stops naming it.");
    }

    [Theory]
    [InlineData("--pdf-profile")]
    public void A_retired_flag_appears_only_on_a_line_that_retires_it(string flag)
    {
        // The other half of the census above: keeping the retired names in the text is deliberate
        // (a silent deletion is how one gets reinvented), but a bare mention re-establishes it.
        string[] lines = [.. Lines(Fs07).Where(line => line.Contains(flag, StringComparison.Ordinal))];

        Assert.NotEmpty(lines);
        foreach (string line in lines)
        {
            Assert.True(
                RetirementMarkers.Any(marker => line.Contains(marker, StringComparison.Ordinal)),
                $"FS-07 names {flag} on a line that does not retire or file it: {line.Trim()}");
        }
    }

    [Fact]
    public void A_retired_flag_does_not_reappear_in_the_shipped_source_either()
    {
        // RE-762. The theory above keeps a retired spelling out of the FS; this keeps it out of
        // the thing a user actually reads. `--pdf-profile` was retired from FS-07 §7 by
        // RE-661 — "has never existed on any FS-10 surface" — and was still sitting in
        // `PdfProfile`'s XML doc comment in src/Rendlio.Render.Pdf/IPdfEmitter.cs, telling
        // IntelliSense that a flag FS-10 §2 does not publish selects the profile, and citing
        // FS-10 §2 for it. No FS census could see it: the guard pinned docs/FS and a doc comment
        // ships from src/. The profile is selected by `--format`, which is what the line says now.
        (string Path, int Number, string Line)[] hits =
        [
            .. ShippedSourceLines()
                .Where(hit => RetiredFlags.Any(flag => RetiredSpelling(flag).IsMatch(hit.Line))),
        ];

        Assert.True(
            hits.Length == 0,
            "shipped source names a flag FS-07 retired: "
            + string.Join("; ", hits.Select(hit => $"{hit.Path}:{hit.Number} {hit.Line.Trim()}")));
    }

    [Fact]
    public void The_shipped_source_sweep_reads_the_file_the_retired_flag_was_hiding_in()
    {
        // Firing control for the sweep above, which passes trivially if it walks nothing. Three
        // halves, because three different mistakes make it vacuous, and they are kept apart so
        // that a legitimate rewording cannot red the control: the walk has to reach the file the
        // phantom was in — asserted on the path alone, whatever that file goes on to say — it has
        // to be reading content and not yielding empty lines, and the matcher has to match.
        Assert.Contains(ShippedSourceLines(), hit => hit.Path == PdfEmitter);

        (string Path, int Number, string Line)[] flags =
        [
            .. ShippedSourceLines().Where(hit => RetiredSpelling("--format").IsMatch(hit.Line)),
        ];

        Assert.NotEmpty(flags);

        // And it is a spelling and not a prefix: under a bare `Contains`, retiring one flag would
        // silently retire every longer flag that starts with it.
        Assert.False(RetiredSpelling("--form").IsMatch("--format"), "the spelling matcher matches a prefix.");
    }

    [Fact]
    public void The_retirement_marker_is_not_a_predicate_every_line_satisfies()
    {
        // The firing control for the theory above. `--dpi` and `--png-pattern` are named in §10 as
        // plain deferrals to FS-10 §2 and carry none of the markers; if they did, the theory would
        // be asserting nothing and would keep passing over a reinstated `--pdf-profile`.
        //
        // This filter used to exclude any line naming `--title`, because §9's retirement sentence
        // named it and would have spoiled the control. RE-666 published that flag and rewrote the
        // sentence, so the exclusion now hid a deferral rather than a retirement — exactly the
        // wrong way round for a control — and it is gone.
        string[] deferrals =
        [
            .. Lines(Fs07).Where(line =>
                line.Contains("--dpi", StringComparison.Ordinal)
                || line.Contains("--png-pattern", StringComparison.Ordinal)),
        ];

        Assert.NotEmpty(deferrals);
        Assert.Contains(
            deferrals,
            line => !RetirementMarkers.Any(marker => line.Contains(marker, StringComparison.Ordinal)));
    }

    [Fact]
    public void Section_7_selects_the_profile_with_the_format_values_FS10_actually_publishes()
    {
        // RE-661 item 1's replacement. §7 no longer names a flag; it maps FS-10 §2's `--format`
        // values onto the §1 enum. That mapping is only true while FS-10 spells the values this
        // way, and FS-10 is free to respell them — this is the line that would notice.
        string section = Section(Fs07, "## 7.");
        string formatRow = Single(
            LinesOf(Section(Fs10, "## 2.")).Where(line => line.TrimStart().StartsWith("| `--format`", StringComparison.Ordinal)),
            "FS-10 §2 `--format` row");

        foreach (string value in FormatValues)
        {
            Assert.Contains($"`{value}`", formatRow, StringComparison.Ordinal);
            Assert.Contains($"`{value}`", section, StringComparison.Ordinal);
        }

        Assert.Contains("PdfProfile.Pdf17", section, StringComparison.Ordinal);
        Assert.Contains("PdfProfile.PdfA2b", section, StringComparison.Ordinal);
        Assert.Contains("public enum PdfProfile { Pdf17, PdfA2b }", Section(Fs07, "## 1."), StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_profile_selector_states_the_mapping_FS10_and_section_7_publish()
    {
        // RE-762. The sibling above holds FS-07 §7's mapping to FS-10 §2's row; this holds the
        // third statement of it, the one a consumer actually reads. `PdfProfile`'s summary is
        // where `--pdf-profile` survived RE-661's retirement for months precisely because no
        // census read it: the FS guard pins docs/FS, and the retired-flag sweep is a negative —
        // it proves a dead spelling is absent, never that what replaced it is true. Inverting
        // this summary's mapping leaves the whole suite green, so the replacement text is held
        // by nothing until here.
        string summary = Plain(ProfileSelectorSummary());

        foreach (string value in FormatValues)
        {
            Assert.Contains($"`{value}`", summary, StringComparison.Ordinal);
        }

        // The pairing, not the prose: each value's profile is the next profile named after it, so
        // the two clauses may be reordered or reworded but not crossed.
        Assert.Equal("Pdf17", ProfileAfter(summary, "`pdf`"));
        Assert.Equal("PdfA2b", ProfileAfter(summary, "`pdfa`"));

        // `png` reaches no profile at all — FS-07 §7's third clause, and the reason this enum has
        // two members and the format table three rows.
        Assert.Null(ProfileAfter(summary, "`png`"));

        // And which value is the default, read off FS-10 rather than restated. Kept separate from
        // the pairing above: a summary that crossed the mapping but kept "default" on the right
        // value would otherwise be carried by the pairing assertion, and vice versa.
        string formatRow = Single(
            LinesOf(Section(Fs10, "## 2.")).Where(line => line.TrimStart().StartsWith("| `--format`", StringComparison.Ordinal)),
            "FS-10 §2 `--format` row");

        string published = Single(
            FormatValues.Where(value => formatRow.Contains($"`{value}` (default)", StringComparison.Ordinal)),
            "FS-10 §2's default `--format` value");

        Assert.Contains("default", Between(summary, $"`{published}`", ProfileAfter(summary, $"`{published}`")!), StringComparison.Ordinal);
    }

    [Fact]
    public void Section_9_reads_the_Title_off_the_IR_and_keeps_the_product_name_FS00_fixed()
    {
        // RE-661 item 2. The Title row reads `IrMeta.Title`, so no flag reaches the emitter at all
        // and RE-762's outcome cannot move this row. The Producer/Creator half is the task description's
        // explicit non-item, pinned here because a reader with a stale copy would "fix" it toward
        // the bare brand — CONTRIBUTING.md and FS-00 §2 say the product is Rendlio Sheets.
        string section = Section(Fs07, "## 9.");

        Assert.Contains("IrMeta.Title", section, StringComparison.Ordinal);
        Assert.Contains("Rendlio Sheets <semver>", section, StringComparison.Ordinal);
        Assert.DoesNotContain("`Rendlio <semver>`", section, StringComparison.Ordinal);

        string titleRow = TitleRow();
        Assert.DoesNotContain("--title", titleRow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_Title_rule_is_one_rule_on_the_two_FS_rows_and_the_emitter_seam()
    {
        // RE-762. Three of the surfaces that state the rule are cross-checked here — §9's row,
        // FS-10 §2's row for the flag that feeds it, and the `PdfDocMeta.Title` remarks a consumer
        // reads in IntelliSense — and they did not say the same thing. §9's row read "omitted when
        // the input is stdin" flat, which discards a Title a piped run explicitly asked for;
        // FS-10 §2 qualifies it with "and no `--title` is given"; the shipped remark had already
        // resolved the ambiguity the narrow way, on its own authority, citing no FS-10 anchor. The
        // discriminating case is the one all three cross-checked here now have to admit: stdin
        // *with* a Title emits it.
        //
        // The cross-check is the point. Asserting three literals would pass on three documents
        // that had each been edited separately — so FS-10's clause is lifted out of FS-10 and
        // required to be in the shipped remark verbatim, which is the direction the drift ran.
        string flagRow = Single(
            LinesOf(Section(Fs10, "## 2.")).Where(line => line.TrimStart().StartsWith("| `--title`", StringComparison.Ordinal)),
            "FS-10 §2 `--title` row");

        string clause = Single(
            [.. StdinClause.Matches(flagRow).Select(match => match.Value)],
            "FS-10 §2's stdin clause for `--title`");

        Assert.Contains("no `--title` is given", clause, StringComparison.Ordinal);
        Assert.Contains(clause, Plain(TitleRemarks()), StringComparison.OrdinalIgnoreCase);

        // §9's row may not name the flag (the test above), so it states the same condition off
        // the IR: the stdin case is the null case, not an override that outranks a Title.
        string titleRow = TitleRow();
        Assert.Contains("in order", titleRow, StringComparison.Ordinal);
        Assert.Contains("the **null** case only", titleRow, StringComparison.Ordinal);
        Assert.Contains("FS-10 §2", titleRow, StringComparison.Ordinal);

        // And the remark cites both rows it is downstream of, so a reader who meets it in
        // IntelliSense can reach the contract instead of taking a comment's word for it. Both
        // anchors, separately: the clause check above passes on a remark that quotes FS-10
        // correctly and attributes it to nobody, which is what the comment did before RE-762 —
        // it had resolved an ambiguity on its own authority and named no row for the reading.
        Assert.Contains("FS-10 §2", TitleRemarks(), StringComparison.Ordinal);
        Assert.Contains("FS-07 §9", TitleRemarks(), StringComparison.Ordinal);
        Assert.Contains("FS-07 OPEN-4", TitleRemarks(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_collision_that_rule_exposed_on_FS10_is_resolved_in_the_row_it_changes()
    {
        // FS-10 OPEN-8 asked how a piped run and a file run of the same bytes could both be
        // byte-identical and carry §9's stem. They cannot; the fixture that wanted it gives both
        // runs a Title instead. A resolution recorded only in the decision row is how the fixture
        // still gets written to the superseded reading, so the `CLI/stdin-stdout` row has to
        // carry the choice — and the row is struck rather than deleted, on FS-06 OPEN-13's and
        // FS-08 OPEN-1's precedent, because a deleted row takes its evidence with it.
        string open8 = Single(
            Lines(Fs10).Where(line => line.TrimStart().StartsWith("| ~~OPEN-8~~", StringComparison.Ordinal)),
            "FS-10 OPEN-8 row");
        Assert.Contains("**RESOLVED**", open8, StringComparison.Ordinal);

        string fixtureRow = Single(
            Lines(Fs10).Where(line => line.TrimStart().StartsWith("| CLI/stdin-stdout |", StringComparison.Ordinal)),
            "FS-10 `CLI/stdin-stdout` fixture row");
        Assert.Contains("--title", fixtureRow, StringComparison.Ordinal);
        Assert.Contains("OPEN-8", fixtureRow, StringComparison.Ordinal);

        // The half it deliberately did not answer stays open on this front, and stays this
        // front's: a resolution that had quietly closed OPEN-4 too would have answered another
        // module's row from outside it, which is what OPEN-8's rejected second candidate was.
        Match open4 = OpenRows()["OPEN-4"];
        Assert.Contains("Open", open4.Groups["state"].Value, StringComparison.Ordinal);
        Assert.Contains("stdin", open4.Groups["decision"].Value, StringComparison.Ordinal);
        Assert.Contains("This front", open4.Groups["owner"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void The_engine_seam_names_which_of_the_two_rows_is_still_open()
    {
        // `ConvertOptions.Title` is the fourth surface of this rule and the only one that makes a
        // claim about an open row's *state*: it says which row still carries the unanswered half.
        // That is the claim which goes stale the moment a row moves, and it did — the remark read
        // "FS-10 OPEN-8 carries what the two documents leave unsettled" while the branch next door
        // was striking OPEN-8. The retired-flag sweep cannot see it: that matches flag spellings,
        // and a stale claim about a struck row contains no flag.
        //
        // So the pairing is pinned, not the prose. The remark has to name the open row and the FS
        // has to agree it is open; it has to call the other one resolved and the FS has to agree it
        // is struck. Neither half is satisfiable alone, and either row changing state reds this —
        // which is the point, because the next edit to either is where the drift would restart.
        string remarks = Plain(TitleRequestRemarks());

        Assert.Contains("Still unsettled is FS-07 OPEN-4", remarks, StringComparison.Ordinal);
        Assert.Contains("Open", OpenRows()["OPEN-4"].Groups["state"].Value, StringComparison.Ordinal);

        Assert.Contains("was FS-10 OPEN-8, and it is resolved", remarks, StringComparison.Ordinal);
        Assert.Contains(
            "**RESOLVED**",
            Single(
                Lines(Fs10).Where(line => line.TrimStart().StartsWith("| ~~OPEN-8~~", StringComparison.Ordinal)),
                "FS-10 OPEN-8 row"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_record_of_what_this_reconciliation_touched_names_every_seam_it_moved()
    {
        // RE-762. The "Filed to other fronts" row is not prose — it is this module's durable
        // record of which surfaces state one rule, and it is what the next contributor to edit any one
        // of them reads to learn about the others. It enumerated three, and the same item then
        // edited a fourth without coming back to it: the register of a touch list, under-counting
        // the touch list, inside the one item whose whole subject is that rule not drifting.
        //
        // So the pairing is pinned rather than the wording. Every seam this file bounds a Title
        // assertion to has to be named in that row, and a fifth surface cannot be asserted here
        // without a constant to bound its paragraph — which reds this until the row names it
        // too. That closes the class; asserting today's four would only close this instance.
        string row = Single(
            LinesOf(Section(Fs07, "### Filed to other fronts"))
                .Where(line => line.StartsWith("| RE-762 |", StringComparison.Ordinal)),
            "FS-07's RE-762 row");

        foreach (string seam in TitleSeams)
        {
            Assert.Contains(seam, row, StringComparison.Ordinal);
        }

        // And no count beside them, because the count is what went stale and not the list. Even a
        // corrected "four" is a claim the next surface falsifies, and one is already in reach:
        // `CanonicalOptions.TitleKey` states the echo half of the same rule and needed no edit,
        // so it is not on the list above and would not make the row wrong — a cardinal would.
        // `Cardinals` is the vocabulary FS-07 spells one in; digits do not read as English here.
        foreach (string cardinal in Cardinals)
        {
            Assert.DoesNotContain($"{cardinal} surfaces", row, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_value_sets_FS07_honours_are_the_ones_FS08_admits_and_the_IR_ships()
    {
        // RE-661 item 4, re-aimed by OPEN-5's resolution. §4 and §11 used to fix butt/miter for
        // both back-ends, and the question was how much that narrowed; they now draw the op's own
        // value, and the question is whether §4's operand table still covers everything FS-08
        // admits. Either way the property is the same one: the three sets — FS-08's prose, the IR
        // enums, and what FS-07 says the back-ends do — have to be the same size. A fourth cap in
        // FS-08 or in `Rendlio.Ir` would now be a value §4 maps nowhere.
        string strokeRow = Single(
            Lines(Fs08).Where(line => line.TrimStart().StartsWith("| `strokePath`", StringComparison.Ordinal)),
            "FS-08 §3.1 `strokePath` row");

        Assert.Contains("cap ∈ {butt, round, square}", strokeRow, StringComparison.Ordinal);
        Assert.Contains("join ∈ {miter, round, bevel}", strokeRow, StringComparison.Ordinal);

        Assert.Equal(Caps, Enum.GetNames<IrLineCap>());
        Assert.Equal(Joins, Enum.GetNames<IrLineJoin>());

        Assert.Contains("three caps and three joins", Section(Fs07, "## 4."), StringComparison.Ordinal);
    }

    [Fact]
    public void The_line_op_FS07_gives_the_two_constants_really_carries_neither_cap_nor_join()
    {
        // §4's closing paragraph and OPEN-5 both rest on this, and it is FS-08's fact, not
        // FS-07's: `line` is the one stroke op FS-07 draws from a constant rather than from the
        // op, and it may be that only while the op carries nothing to draw from. If `line` ever
        // grew a cap, §4's Line row would be overriding a value the producer had set.
        string lineRow = Single(
            Lines(Fs08).Where(line => line.TrimStart().StartsWith("| `line`", StringComparison.Ordinal)),
            "FS-08 §3.1 `line` row");

        Assert.DoesNotContain("cap", lineRow, StringComparison.Ordinal);
        Assert.DoesNotContain("join", lineRow, StringComparison.Ordinal);
    }

    [Fact]
    public void The_stroke_operands_both_back_ends_write_are_stated_where_an_emitter_reads_them()
    {
        // What OPEN-5 replaced the report obligation with, and it inherits that obligation's
        // siting argument. FS-00 §10 made an entry non-optional while the values were narrowed,
        // and the entry was stated in §4 — the section an emitter author reads for op
        // behaviour — rather than only in the decision row that tracked it. Honouring the values
        // removed the deviation, so what §4 now owes that reader is the mapping itself, in the
        // same place: an emitter child that had to derive `1 J` for itself is one that can derive
        // it wrong, and §11's raster column is the only thing making the two back-ends' answers
        // one answer.
        string section = Section(Fs07, "## 4.");

        Assert.Contains("| IR value | PDF operand (§4) | Skia (§11) |", section, StringComparison.Ordinal);
        foreach (string cap in Caps)
        {
            Assert.Contains($"`SKStrokeCap.{cap}` |", section, StringComparison.Ordinal);
        }

        foreach (string join in Joins)
        {
            Assert.Contains($"`SKStrokeJoin.{join}` |", section, StringComparison.Ordinal);
        }

        // The obligation that is gone, asserted as gone. FS-09 §6's aggregation rule still stands
        // — it is quoted, because §4 citing it was the load-bearing part of the old entry and a
        // later child re-introducing one would have to satisfy it — but §4 no longer prescribes an
        // entry for a cap or a join, because there is no longer a deviation to describe.
        Assert.DoesNotContain("approximated` entry", section, StringComparison.Ordinal);
        Assert.Contains("no report entry for a stroke's cap or join", section, StringComparison.Ordinal);

        string fs09 = Section(Fs09, "## 6.");
        Assert.Contains("the detail describes the *rule* that fired, not the occurrence", fs09, StringComparison.Ordinal);
        Assert.Contains("same `(featureId, status)` aggregates `count`", fs09, StringComparison.Ordinal);
    }

    [Fact]
    public void The_StrokePath_declaration_OPEN5_prices_is_the_one_section_1_publishes()
    {
        // OPEN-5's cost is an argument about a signature, so it quotes one, and a quote that
        // drifts from §1 prices the wrong branch. That is not hypothetical: §1 grew `cap` and
        // `join` (consequence 4, binding FS-08 §3.1's op), which paid the seam cost this row was
        // still charging for — the row and the declaration were wrong together, and each moved
        // once. What the row may no longer say is that honouring all six widens `IPdfEmitter`.
        string declared = Declaration(Fs07, "void StrokePath(");

        Assert.Equal(
            "void StrokePath(IReadOnlyList<IrPathSeg> path, uint rgba, double widthPt, "
            + "IReadOnlyList<double>? dash, IrLineCap cap, IrLineJoin join)",
            declared);
        string open5 = OpenRows()["OPEN-5"].Value;
        Assert.Contains($"`{declared}`", open5, StringComparison.Ordinal);
        Assert.False(
            open5.Contains("widens the seam", StringComparison.Ordinal),
            "OPEN-5 still prices honouring all six as a widening of IPdfEmitter, which §1 consequence 4 "
            + "has already paid for. Re-quoting the declaration without re-pricing the branch is half a fix.");
    }

    [Fact]
    public void The_advance_OPEN6_tracked_arrives_through_the_declaration_and_the_row_says_so()
    {
        // RE-765. §4's TJ rule and its /W array both need the font's own advance per gid; the
        // handoff carried four members and none of them was it, and §4 said so while shipping a
        // fallback. FS-06 §11.6 answered by growing the handoff, so three things had to move
        // together and this is what keeps them together: the declaration carries the two values,
        // §4 says what it does with them, and the row records an answer rather than a wait.
        //
        // The row is the half that rots silently. A state still reading "documented fallback in
        // force" over a rule §4 now states outright would send an emitter child to implement the
        // fallback — exact, but not the rule — and nothing else in the tree would object.
        string declared = Declaration(Fs07, "void EmbedFont(");

        // `synthetic` is FS-06 §14's flags and arrived by the same argument this row is about
        // (RE-1150): it is not inside `subsetBytes` either — the subset is the face that WAS used
        // and describes itself truthfully — so FS-06 §11.6 hands it over rather than letting this
        // front derive it. Pinned here for the reason the advance pair is: the whole point of the
        // declaration is that both fronts read one list.
        Assert.Equal(
            "void EmbedFont(IrFont font, ReadOnlyMemory<byte> subsetBytes, string subsetTag, "
            + "IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode, "
            + "IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm, ushort glyphCount, "
            + "SyntheticStyle synthetic, FontDescriptorFacts descriptor)",
            declared);

        string mapping = Section(Fs07, "## 4.");
        Assert.Contains("gidToAdvance", mapping, StringComparison.Ordinal);
        Assert.Contains("advance × 1000 / unitsPerEm", mapping, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing hands that number over", mapping, StringComparison.Ordinal);

        string open6 = OpenRows()["OPEN-6"].Value;
        Assert.Contains("Resolved", open6, StringComparison.Ordinal);
        Assert.Contains("FS-06", open6, StringComparison.Ordinal);
        Assert.False(
            open6.Contains("documented fallback in force", StringComparison.Ordinal),
            "OPEN-6 still advertises a fallback for a question §4 now answers, which is the one "
            + "state that tells a child to build the wrong thing.");

        // RE-862. The Decision cell is the half that rots the other way, and the three assertions
        // above cannot see it — they are satisfied by the State cell alone. It holds the question's
        // premise as filed ("hands over exactly four members ... and §1's `EmbedFont` takes exactly
        // those"), which was true when the row was opened and is false now, so it is scoped to
        // filing time rather than corrected. Both halves of that are pinned because either edit
        // alone still satisfies the other: correcting the cardinal in place reads as current text
        // and destroys the record of what was asked, which no other cell keeps, while leaving it
        // unscoped is a present-tense assertion contradicting §1 of this same document.
        string decision = OpenRows()["OPEN-6"].Groups["decision"].Value;

        Assert.True(
            decision.Contains("exactly four members", StringComparison.Ordinal),
            "OPEN-6's Decision cell no longer preserves the four-member handoff the row was filed "
            + "against. That cardinal is the question's premise, not a fact to keep current.");
        Assert.True(
            decision.Contains("as filed", StringComparison.OrdinalIgnoreCase),
            "OPEN-6's Decision cell states the four-member handoff without scoping it to filing "
            + "time, so it reads as current and contradicts §1's seven-argument EmbedFont.");
    }

    [Fact]
    public void Section_8_2_defers_the_options_digest_to_the_front_that_defines_it()
    {
        // RE-661 item 3, and the round-1 finding behind it: the operand looked undefined and was
        // not. The value of the section is the split — this front is *handed* the 16 bytes — and
        // the citation, because a second spelling of `canonicalizedOptionsJson` is a second
        // document ID. Both halves are pinned, including that FS-10 §7.1 and its implementation
        // are still where §8.2 sends the reader.
        string section = Section(Fs07, "## 8.");

        Assert.Contains("FS-10 §7.1", section, StringComparison.Ordinal);
        Assert.Contains("src/Rendlio.Engine/CanonicalOptions.cs", section, StringComparison.Ordinal);
        Assert.Contains("byte[] DocumentId /*16 bytes*/", section, StringComparison.Ordinal);
        Assert.Contains("byte[] DocumentId /*16 bytes*/", Section(Fs07, "## 1."), StringComparison.Ordinal);

        Assert.Contains(
            "### 7.1 Canonical options form — `canonicalizedOptionsJson`",
            Doc(Fs10),
            StringComparison.Ordinal);
        Assert.True(File.Exists(Repo("src/Rendlio.Engine/CanonicalOptions.cs")));

        // RE-667: §8.2 names BOTH `xmpMM` ids, and that is the half worth pinning. It named only
        // `DocumentID` until the ADR-001 spike measured the packet PdfSharp writes and found two
        // random uuids in it — at which point an emitter had to put *something* in `InstanceID`,
        // the clause said nothing, and the addendum's fixup instruction cited §8.2 for a rule §8.2
        // did not contain. A child would have implemented an inference believing it had read a
        // requirement. Losing the sentence again would restore exactly that gap, silently.
        foreach (string id in (string[])["xmpMM:DocumentID", "xmpMM:InstanceID"])
        {
            Assert.Contains($"`{id}`", section, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Sections_10_and_12_hand_the_bytes_to_the_single_write_site_FS12_owns()
    {
        // RE-661 item 7. `EndDoc()` returns `byte[]`; an emitter that opened a FileStream would
        // defeat FS-12 §10's temp-then-rename protocol exactly — a multi-page PNG set promoted
        // page by page is the partial output that protocol exists to forbid.
        string png = Section(Fs07, "## 10.");
        string budget = Section(Fs07, "## 12.");

        Assert.Contains("PartialOutputScope", png, StringComparison.Ordinal);
        Assert.Contains("OutputProtocol", png, StringComparison.Ordinal);
        Assert.Contains(".rendlio-partial", png, StringComparison.Ordinal);
        Assert.Contains("FS-12 §10", png, StringComparison.Ordinal);
        Assert.Contains("FS-12 §10", budget, StringComparison.Ordinal);
        Assert.Contains("byte[] EndDoc();", Section(Fs07, "## 1."), StringComparison.Ordinal);

        string fs12 = Doc(Fs12);
        Assert.Contains("public sealed class PartialOutputScope", fs12, StringComparison.Ordinal);
        Assert.Contains("public static class OutputProtocol", fs12, StringComparison.Ordinal);
        Assert.True(File.Exists(Repo("src/Rendlio.Engine/PartialOutputScope.cs")));
        Assert.True(File.Exists(Repo("src/Rendlio.Engine/OutputProtocol.cs")));
    }

    [Fact]
    public void The_ownership_paragraph_gives_the_engine_half_away_by_name()
    {
        // RE-661 item 8. The three consequences the module then repeats — names no flag of its
        // own, computes no digest, opens no FileStream — are only derivable from a stated
        // ownership line, and this is it.
        string purpose = Section(Fs07, "## Purpose");

        Assert.Contains("src/Rendlio.Engine", purpose, StringComparison.Ordinal);
        Assert.Contains("FS-10's", purpose, StringComparison.Ordinal);
        Assert.Contains("IPdfEmitter", purpose, StringComparison.Ordinal);
    }

    [Fact]
    public void Section_11_names_a_font_accessor_that_exists_with_that_signature()
    {
        // RE-661 item 6. The table used to call it `typefaceFromFontId` and define it nowhere.
        // This is the pin that makes renaming `GetFace` a red test rather than a stale FS.
        string section = Section(Fs07, "## 11.");

        Assert.Contains("FontResolver.GetFace(int irFontId)", section, StringComparison.Ordinal);
        Assert.Contains("public ResolvedFont GetFace(int irFontId)", RepoText("src/Rendlio.Text/FontResolver.cs"), StringComparison.Ordinal);
        Assert.Contains("FontResolver.GetFace(int irFontId)", Doc(Fs06), StringComparison.Ordinal);
    }

    [Fact]
    public void The_retired_accessor_name_survives_only_in_the_sentence_retiring_it()
    {
        // Same discipline as the retired flags: named once, as retired, and nowhere else in the
        // normative tree.
        string[] hits = [.. Lines(Fs07).Where(line => line.Contains("typefaceFromFontId", StringComparison.Ordinal))];

        Assert.Single(hits);
        Assert.Contains("retired", hits[0], StringComparison.Ordinal);
        Assert.DoesNotContain("typefaceFromFontId", Doc(Fs06), StringComparison.Ordinal);
    }

    [Fact]
    public void The_rasteriser_reaches_the_face_without_a_reference_that_would_break_FS00_R1()
    {
        // RE-661 item 6's direction, and the reason it is a rule rather than a note: the obvious
        // implementation — reference `Rendlio.Text` from `Rendlio.Render.Png` — hands the
        // rasteriser a transitive path to the spreadsheet model. The premise is the two references
        // below; the pin is that the emitter projects still have none.
        string section = Section(Fs07, "## 11.");

        Assert.Contains("FS-00 §3 R1", section, StringComparison.Ordinal);
        Assert.Contains("injected delegate", section, StringComparison.Ordinal);

        string text = RepoText("src/Rendlio.Text/Rendlio.Text.csproj");
        Assert.Contains("Rendlio.Model.csproj", text, StringComparison.Ordinal);
        Assert.Contains("Rendlio.Ooxml.csproj", text, StringComparison.Ordinal);

        foreach (string emitter in EmitterProjects)
        {
            Assert.DoesNotContain("Rendlio.Text.csproj", RepoText(emitter), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_M1_image_fallback_names_a_registered_feature_and_a_fixture_that_carries_the_op()
    {
        // RE-661 item 10, and it still holds with the fallback's SCOPE narrowed rather than gone.
        // §6's table was unreachable when this row was written, so the fallback was what every
        // `image` op met; the PDF back-end now draws the op (RE-1231) and the fallback is what a
        // payload no row of that table reaches meets — a JPEG row 2 would have to decode (OPEN-26),
        // undecodable bytes, a codec token that is not the bytes' codec. What the assertions below
        // check is unchanged either way: a documented fallback that reports needs a registered id
        // to attach to, and is justified by a fixture that really does carry the op.
        string section = Section(Fs07, "## 6.");

        Assert.Contains("F-PDF-images", section, StringComparison.Ordinal);
        Assert.Contains("unsupported", section, StringComparison.Ordinal);
        Assert.Contains("spec/fixtures/IR/zorder-standard", section, StringComparison.Ordinal);

        string registry = RepoText("spec/features.yaml");
        Assert.Contains(registry.Split('\n').Where(line => line.Contains("F-PDF-images", StringComparison.Ordinal)), line => line.Contains("fs: FS-07", StringComparison.Ordinal));

        string fixture = Encoding.UTF8.GetString(Goldens.ReadAllBytes(ZOrderStandard));
        Assert.Contains("\"op\": \"image\"", fixture, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_open_decision_names_an_owner_and_a_state_from_the_declared_vocabulary()
    {
        // RE-661 item 9, and the property FS-12's register is already held to: a row left
        // un-owned is the defect, not a row left open. An owner and a state are what let a child
        // lane tell "waiting on a spike" from "shipping a fallback you must not close".
        Dictionary<string, Match> rows = OpenRows();

        // The vocabulary is the section's to declare, not this array's to invent: a word only this
        // file knows is one a reader of the FS cannot look up, and one only the FS knows is one
        // this assertion would reject. Both halves have to name all four.
        string section = Section(Fs07, "## Open decisions");
        foreach (string declared in DeclaredStates)
        {
            Assert.Contains($"`{declared}`", section, StringComparison.Ordinal);
        }

        Assert.True(rows.Count >= 7, $"FS-07's Open table parsed as {rows.Count} rows — the column shape moved.");
        for (int number = 1; number <= rows.Count; number++)
        {
            Assert.True(rows.ContainsKey($"OPEN-{number}"), $"FS-07's Open table skips OPEN-{number}.");
        }

        foreach ((string id, Match row) in rows)
        {
            string owner = row.Groups["owner"].Value.Trim();
            string state = row.Groups["state"].Value.Trim();

            Assert.False(owner.Length == 0 || owner == "—", $"{id} has no owner.");
            Assert.False(state.Length == 0 || state == "—", $"{id} has no state.");
            Assert.True(
                DeclaredStates.Any(declared => state.Contains(declared, StringComparison.Ordinal)),
                $"{id}'s state is '{state}', none of {string.Join(" / ", DeclaredStates)}.");
        }
    }

    [Fact]
    public void The_open_table_header_declares_the_columns_the_row_regex_reads()
    {
        // The row regex above reads owner from cell 3 and state from cell 4. Swapping the columns
        // would leave every row still matching and every assertion still passing, on the wrong
        // cells — this is what stops that.
        string header = Single(
            Lines(Fs07).Where(line => line.StartsWith("| # | Decision |", StringComparison.Ordinal)),
            "FS-07 Open-decisions header");

        Assert.Equal("| # | Decision | Owner | State | Discovery task |", header.Trim());
    }

    [Fact]
    public void Every_item_FS07_filed_to_another_front_is_cited_in_both_of_its_tables()
    {
        // The done-when the task description set: the filed ids are written back into FS-07's Open table.
        // Either table alone is half a record — an OPEN row naming an id nobody can look up, or a
        // filed row no open decision points at.
        string filedSection = Section(Fs07, "### Filed to other fronts");
        string[] openRowLines = [.. OpenRows().Values.Select(match => match.Value)];

        string[] cited = [.. openRowLines.SelectMany(row => FiledId.Matches(row).Select(match => match.Value)).Distinct().Order(StringComparer.Ordinal)];
        string[] tabled =
        [
            .. LinesOf(filedSection)
                .Where(line => line.StartsWith("| RE-", StringComparison.Ordinal))
                .Select(line => FiledId.Match(line).Value)
                .Distinct()
                .Order(StringComparer.Ordinal),
        ];

        Assert.NotEmpty(cited);
        Assert.Equal(cited, tabled);

        // RE-763 is the outcome a reconciliation has to be able to reach: the gap was not one.
        // It is recorded by id in the section's prose and is deliberately not a row — a row would
        // read as outstanding, and the id is quoted in this branch's history either way.
        Assert.DoesNotContain("RE-763", string.Join(", ", tabled), StringComparison.Ordinal);
        Assert.Contains("RE-763", filedSection, StringComparison.Ordinal);
        Assert.Contains("cancelled", filedSection, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_repo_path_FS07_cites_exists()
    {
        // FS-07 justifies rules by pointing at code — a csproj's own reasons, the write site, the
        // canonicaliser, the fixture carrying an `image` op. A citation that has been renamed
        // reads exactly like one that has not.
        var citation = new Regex(@"`(?<path>(?:src|tests|tools|spec|docs)/[A-Za-z0-9._/-]+)`");
        string[] cited = [.. citation.Matches(Doc(Fs07)).Select(match => match.Groups["path"].Value).Distinct().Order(StringComparer.Ordinal)];

        Assert.NotEmpty(cited);
        foreach (string path in cited)
        {
            string absolute = Repo(path);
            Assert.True(File.Exists(absolute) || Directory.Exists(absolute), $"FS-07 cites {path}, which does not exist.");
        }
    }

    [Fact]
    public void Every_ADR001_addendum_section_FS07_sends_a_child_to_resolves_there()
    {
        // RE-667 turned the ADR into a destination with parts. FS-07 §2 and the OPEN-1 row route an
        // emitter child by section — read §A.6 before writing a line, read §A.7 before writing a
        // `PackageReference` — and the sibling test above proves only that the file is there. A
        // renumbered addendum leaves those pointers landing in the middle of an argument about
        // something else, which reads exactly like landing on the rule they were sent for.
        //
        // `## Addendum A` is checked as an identifier rather than as a heading style: FS-07 §2's
        // checkpoint says the outcome is "recorded as an ADR-001 addendum", so moving the addendum
        // to an ADR number of its own would leave that phrase, and the OPEN-1 row that repeats it,
        // pointing at nothing — which is the addendum's own stated reason for living in this file.
        string adr = RepoText(Adr001);
        Assert.Contains("## Addendum A", adr, StringComparison.Ordinal);

        string[] anchors =
        [
            .. AddendumAnchor.Matches(Doc(Fs07))
                .Select(match => match.Groups["section"].Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        Assert.NotEmpty(anchors);
        foreach (string anchor in anchors)
        {
            Assert.Contains($"\n### {anchor} ", adr, StringComparison.Ordinal);
        }

        // The verdict that carries an obligation into the children rather than just a reading:
        // §A.4's uuid fixup is what "with a named workaround" names, and §A.6 instruction 5 makes
        // it non-optional. Spelled once, in both documents, or a child inherits whichever half it
        // read and the two records disagree about whether criterion 2 fired.
        const string Criterion2 = "pass with a named workaround in the emitter layer";
        Assert.Contains(Criterion2, adr, StringComparison.Ordinal);
        Assert.Contains(Criterion2, Doc(Fs07), StringComparison.Ordinal);

        // FS-07 §2 counts the instructions — "its nine instructions are the conditions those two
        // verdicts hold under". The count is read off §A.6 and the sentence next door has to spell
        // it, so a tenth instruction cannot leave a cardinal behind: prose numbers are exactly what
        // nothing else in the build notices.
        int instructions = InstructionItem.Count(Section(Adr001, "### A.6"));
        Assert.InRange(instructions, 1, Cardinals.Length - 1);
        Assert.Contains($"{Cardinals[instructions]} instructions", Doc(Fs07), StringComparison.Ordinal);
    }

    [Fact]
    public void FS06_mirrors_the_second_handoff_without_restating_FS07s_rule()
    {
        // RE-661 item 6's mirror line, and the task description's constraint on it: FS-06 records that the
        // handoff exists and names its own side of it; *how* the rasteriser reaches it is FS-07
        // §11's rule and is stated there once. Two normative statements of one seam is how the
        // seam ends up with two answers.
        string section = Section(Fs06, "## 11.");

        Assert.Contains("FontResolver.GetFace(int irFontId)", section, StringComparison.Ordinal);
        Assert.Contains("FS-07 §11", section, StringComparison.Ordinal);
        Assert.DoesNotContain("injected delegate", section, StringComparison.Ordinal);
    }

    /// <summary>FS-07 §9's Title row, which the module's own rule against naming a flag applies to.</summary>
    private static string TitleRow() => Single(
        Lines(Fs07).Where(line => line.TrimStart().StartsWith("| Title |", StringComparison.Ordinal)),
        "FS-07 §9 Title row");

    /// <summary>
    /// The <c>PdfProfile</c> summary, bounded like <see cref="TitleRemarks"/>: from the
    /// <c>&lt;summary&gt;</c> that opens the enum's doc comment to the <c>&lt;/summary&gt;</c>
    /// that closes it. Bounded rather than read whole because <c>PdfDocMeta</c>'s own remarks,
    /// further down the same file, name the format values too.
    /// </summary>
    private static string ProfileSelectorSummary()
    {
        string[] lines = LinesOf(RepoText(PdfEmitter));
        int start = Array.FindIndex(lines, line => line.Contains("The conformance profile one emission targets", StringComparison.Ordinal));
        Assert.True(start >= 0, $"{PdfEmitter} has no PdfProfile summary.");

        int end = Array.FindIndex(lines, start, line => line.TrimStart().StartsWith("/// </summary>", StringComparison.Ordinal));
        Assert.True(end > start, $"{PdfEmitter}'s PdfProfile summary is never closed.");

        return string.Join('\n', lines[start..end]);
    }

    /// <summary>
    /// The first <c>PdfProfile</c> member named after <paramref name="value"/> in
    /// <paramref name="summary"/>, or <see langword="null"/> when none is — which is the answer
    /// for the value that selects the rasteriser instead.
    /// </summary>
    private static string? ProfileAfter(string summary, string value)
    {
        int at = summary.IndexOf(value, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{PdfEmitter}'s PdfProfile summary does not name {value}.");

        return ProfileNames
            .Select(name => (Name: name, At: summary.IndexOf(name, at, StringComparison.Ordinal)))
            .Where(hit => hit.At >= 0)
            .OrderBy(hit => hit.At)
            .Select(hit => hit.Name)
            .FirstOrDefault();
    }

    /// <summary>The text between the first <paramref name="from"/> and the <paramref name="to"/> that follows it.</summary>
    private static string Between(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"the summary does not name {from}.");

        int end = text.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, $"the summary does not name {to} after {from}.");

        return text[start..end];
    }

    /// <summary>
    /// The <c>PdfDocMeta</c> remarks paragraph about <see cref="string"/> <c>Title</c>: from the
    /// sentence that opens it to the <c>&lt;/para&gt;</c> that closes it. Bounded rather than
    /// read whole, so an assertion cannot be satisfied by a sentence elsewhere in the file.
    /// </summary>
    private static string TitleRemarks()
    {
        string[] lines = LinesOf(RepoText(PdfEmitter));
        int start = Array.FindIndex(lines, line => line.Contains("is the resolved title", StringComparison.Ordinal));
        Assert.True(start >= 0, $"{PdfEmitter} has no PdfDocMeta.Title remarks paragraph.");

        int end = Array.FindIndex(lines, start, line => line.TrimStart().StartsWith("/// </para>", StringComparison.Ordinal));
        Assert.True(end > start, $"{PdfEmitter}'s Title remarks paragraph is never closed.");

        return string.Join('\n', lines[start..end]);
    }

    /// <summary>
    /// The <c>ConvertOptions.Title</c> remarks paragraph that says what the request does not
    /// answer, bounded like <see cref="TitleRemarks"/>. Bounding matters more here: the paragraph
    /// before it names FS-07 §9 and FS-10 §7.1 too, so a whole-file read would let the paragraph
    /// this test is about be deleted outright without the assertions noticing.
    /// </summary>
    private static string TitleRequestRemarks()
    {
        string[] lines = LinesOf(RepoText(EngineOptions));
        int start = Array.FindIndex(lines, line => line.Contains("resolves FS-07 §9's field", StringComparison.Ordinal));
        Assert.True(start >= 0, $"{EngineOptions} has no ConvertOptions.Title resolution paragraph.");

        int end = Array.FindIndex(lines, start, line => line.TrimStart().StartsWith("/// </para>", StringComparison.Ordinal));
        Assert.True(end > start, $"{EngineOptions}'s Title resolution paragraph is never closed.");

        return string.Join('\n', lines[start..end]);
    }

    /// <summary>
    /// An XML doc comment as the Markdown it restates: <c>&lt;c&gt;</c> becomes a backtick and the
    /// comment marker and its wrapping become single spaces, so a clause lifted out of the FS can
    /// be looked for in it without either document having to spell the other's markup.
    /// </summary>
    private static string Plain(string xmlDoc) => string.Join(
        ' ',
        xmlDoc
            .Replace("<c>", "`", StringComparison.Ordinal)
            .Replace("</c>", "`", StringComparison.Ordinal)
            .Replace("///", " ", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// One retired flag as it would reappear: the exact spelling, not a prefix of a longer flag.
    /// </summary>
    private static Regex RetiredSpelling(string flag) => new(Regex.Escape(flag) + "(?![a-z0-9-])");

    /// <summary>
    /// Every line of every C# file the package compiles, with where it came from. Build output is
    /// skipped: <c>obj/</c> holds generated sources that are present only after a build, and a
    /// census whose result depends on whether the tree is warm is not a census.
    /// </summary>
    private static IEnumerable<(string Path, int Number, string Line)> ShippedSourceLines()
    {
        string root = Repo(ShippedSource);

        foreach (string absolute in Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !BuildOutput.IsMatch(path.Replace(Path.DirectorySeparatorChar, '/')))
            .OrderBy(path => path, StringComparer.Ordinal))
        {
            string relative = ShippedSource + '/'
                + Path.GetRelativePath(root, absolute).Replace(Path.DirectorySeparatorChar, '/');

            int number = 0;
            foreach (string line in File.ReadLines(absolute))
            {
                yield return (relative, ++number, line);
            }
        }
    }

    private static Dictionary<string, Match> OpenRows() =>
        OpenRow.Matches(Doc(Fs07)).ToDictionary(match => match.Groups["id"].Value, match => match, StringComparer.Ordinal);

    private static IReadOnlyCollection<string> PublishedOptions() =>
        [.. OptionRow.Matches(Doc(Fs10)).Select(match => match.Groups["flag"].Value).Distinct(StringComparer.Ordinal)];

    /// <summary>The text from a heading to the next heading of the same or a shallower level.</summary>
    private static string Section(string document, string heading)
    {
        string[] lines = Lines(document);
        int start = Array.FindIndex(lines, line => line.StartsWith(heading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"{document} has no heading starting '{heading}'.");

        int depth = heading.TakeWhile(character => character == '#').Count();
        string next = new string('#', depth) + " ";
        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith(next, StringComparison.Ordinal) || (depth > 2 && line.StartsWith("## ", StringComparison.Ordinal)));

        return string.Join('\n', lines[start..(end < 0 ? lines.Length : end)]);
    }

    /// <summary>
    /// A declaration a fenced block spells, whitespace-normalised onto one line and stripped of
    /// its terminating semicolon. §1 wraps its longer members — <c>PdfDocMeta</c>,
    /// <c>EmbedFont</c>, <c>StrokePath</c>, <c>Line</c> — across two physical lines, and a
    /// Markdown table cell cannot hold a newline, so the joined form is the only one a decision
    /// row can quote. Joining here rather than unwrapping §1 is what keeps a re-wrap from reading
    /// as a change to the contract; <c>Fs06SubsetContractTests.ParameterList</c> normalises the
    /// same block for the same reason.
    /// </summary>
    private static string Declaration(string document, string member)
    {
        string[] lines = Lines(document);
        string opening = Single(
            lines.Where(line => line.TrimStart().StartsWith(member, StringComparison.Ordinal)),
            $"{document} declaration starting '{member}'");

        int start = Array.IndexOf(lines, opening);
        int end = Array.FindIndex(lines, start, line => line.TrimEnd().EndsWith(';'));
        Assert.True(end >= start, $"{document}'s '{member}' declaration is never terminated.");

        return string.Join(
            ' ',
            string.Join('\n', lines[start..(end + 1)]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .TrimEnd(';');
    }

    private static string Single(IEnumerable<string> matches, string what)
    {
        string[] found = [.. matches];
        Assert.True(found.Length == 1, $"{what}: expected exactly one line, found {found.Length}.");
        return found[0];
    }

    private static string[] Lines(string document) => LinesOf(Doc(document));

    private static string[] LinesOf(string text) => text.Split('\n');

    private static string Doc(string relative) => RepoText(relative);

    private static string RepoText(string relative) => File.ReadAllText(Repo(relative));

    private static string Repo(string relative) => Goldens.ResolveRepositoryPath(relative);
}
