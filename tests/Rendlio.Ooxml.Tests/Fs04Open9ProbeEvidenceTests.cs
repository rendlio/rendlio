using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-04 §1's classic <c>dataBar</c> default column (open decision 9).
/// <para>
/// Those five values are normative FS text whose entire justification is one document —
/// the unpublished oracle-probe record FS-04-open-9 — recording what licensed Excel did with one
/// committed workbook. Unlike the FS-01 probe, the driver survives
/// (<c>tools/oracle-probe/fs04-open-9.ps1</c>), so the observations CAN be re-derived; but they can
/// only be re-derived against the bytes they were taken from. This class protects that pairing, on
/// the same model as <see cref="Fs01ProbeEvidenceTests"/>.
/// </para>
/// <para>Three kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>the fixture regenerated or edited, so the recorded SHA-256 describes other bytes;</item>
/// <item>FS-04 §1's table edited without the reader, or the reader without the table, so the
/// normative default and the shipped default diverge silently;</item>
/// <item>the probe record's own summary table edited away from §1's, so the two documents disagree
/// about what was measured.</item>
/// </list>
/// </summary>
public sealed class Fs04Open9ProbeEvidenceTests
{
    // Unpublished maintainer records: this repository does not carry them, so a test that
    // reads one is skipped with this reason rather than left to fail on a missing file.
    private const string Unpublished =
        "Reads an unpublished maintainer record that this repository does not carry.";

    private const string ProbeRecord = "unpublished oracle-probe record FS-04-open-9";

    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    private const string FixtureReadme = "spec/fixtures/CF/data-bar-classic-defaults/README.md";

    private const string Driver = "tools/oracle-probe/fs04-open-9.ps1";

    /// <summary>The Excel build every reading in the probe record is stated against.</summary>
    private const string ObservedBuild = "16.0.20326.20100";

    /// <summary>
    /// Probe record §2's input row: the relative path and the SHA-256 the document says the
    /// observations were made against. Same shape as the FS-01 record's, deliberately.
    /// </summary>
    /// <summary>
    /// Any SHA-256-shaped literal, wherever a document in the trail writes one — table cell or
    /// running prose. Lower-case only, which is the form <see cref="Sha256"/> produces and every
    /// document currently states.
    /// </summary>
    private static readonly Regex Sha256Literal = new(
        @"\b[0-9a-f]{64}\b",
        RegexOptions.None);

    private static readonly Regex HashRow = new(
        @"^\|[^|]*\|\s*`(?<path>spec/fixtures/[^`]+\.xlsx)`\s*\|\s*`(?<sha>[0-9a-f]{64})`\s*\|",
        RegexOptions.Multiline);

    /// <summary>
    /// The five attributes of FS-04 §1's classic default column, the token the FS must state for
    /// each, and the value the reader must produce. This array IS the double entry: the FS cell and
    /// the <see cref="DataBarSpec"/> member are asserted against one literal, so changing either
    /// one alone fails.
    /// </summary>
    private static readonly (string Attribute, string Token, string DocToken, Func<DataBarSpec, bool> Holds)[]
        ClassicDefaults =
        [
            ("@gradient", "**1**", "<c>gradient</c> 1", static bar => bar.Gradient),
            ("@border", "**0**", "<c>border</c> 0", static bar => !bar.Border),
            ("@axisPosition", "**none**", "<c>axisPosition</c> <c>none</c>",
                static bar => bar.AxisPosition == DataBarAxisPosition.None),
            ("@negativeBarColorSameAsPositive", "**1**", "<c>negativeBarColorSameAsPositive</c> 1",
                static bar => bar.NegativeSameAsPositive),
            ("@direction", "**context**", "<c>direction</c> <c>context</c>",
                static bar => bar.Direction == DataBarDirection.Context),
        ];

    /// <summary>
    /// The <b>third</b> column of the same table — "x14 default, for contrast" — as the FS cell and
    /// as the predicate a <see cref="DataBarSpec"/> satisfies when it carries that value.
    /// <c>@border</c> is absent on purpose: §1 states no x14 default for it at all, so it has no
    /// value to compare and is asserted as that instead.
    /// </summary>
    /// <remarks>
    /// <b>No reader produces this column, and that is the point.</b> It used to be
    /// <c>ReadExtensionDataBar</c>'s output for an <c>x14:dataBar</c> stating nothing, and pinning
    /// it there was what made the column a live default rather than a contrast — after which §1's
    /// "an attribute the x14 element omits overrides nothing" could not be honoured, because an
    /// omitted attribute had already been given a value. The five are nullable now
    /// (<see cref="The_x14_reader_materialises_none_of_the_contrast_column"/>), so this column is
    /// carried here as CLR values, each pinned to its FS cell, and compared against the classic
    /// column below.
    /// </remarks>
    private static readonly (string Attribute, string Cell, Func<DataBarSpec, bool> ClassicAgrees)[] X14Defaults =
        [
            ("@gradient", "1", static bar => bar.Gradient),
            ("@axisPosition", "automatic",
                static bar => bar.AxisPosition == DataBarAxisPosition.Automatic),
            ("@negativeBarColorSameAsPositive", "0", static bar => !bar.NegativeSameAsPositive),
            ("@direction", "context", static bar => bar.Direction == DataBarDirection.Context),
        ];

    [Fact(Skip = Unpublished)]
    public void The_probe_records_hash_is_the_committed_fixtures_hash()
    {
        // The one thing that makes a re-run meaningful. If the generator changes and this hash is
        // not updated in the same commit, FS-04 §1 cites a measurement of bytes that no longer
        // exist — and nothing else would notice, because the fixture-vs-generator test would still
        // pass against the new bytes.
        Dictionary<string, string> recorded = RecordedHashes();

        recorded.ShouldNotBeEmpty();
        foreach ((string relative, string expected) in recorded)
        {
            Sha256(RepoFile(relative)).ShouldBe(expected, relative);
        }
    }

    [Fact(Skip = Unpublished)]
    public void No_document_in_the_trail_carries_a_stale_hash()
    {
        // The record's table is not the only place the hash is written down: the fixture README
        // states it too, in prose, so `HashRow` never sees it. Regenerate the fixture, update the
        // record, and the README keeps vouching for bytes that no longer exist — with every other
        // test in this class green. So every SHA-256-shaped literal anywhere in the trail is held
        // to the committed input, and a second hash added to any of these documents is caught by
        // the same rule rather than needing a new one.
        string committed = Sha256(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults));
        int seen = 0;

        foreach (string document in new[] { ProbeRecord, Fs04, FixtureReadme, "tools/oracle-probe/README.md" })
        {
            foreach (Match literal in Sha256Literal.Matches(Doc(document)))
            {
                literal.Value.ShouldBe(committed, $"{document} states a hash that is not the input's");
                seen++;
            }
        }

        // Non-vacuity: the loop above passes trivially if the documents stopped stating a hash at
        // all, which is itself the evidence trail coming apart.
        seen.ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact(Skip = Unpublished)]
    public void The_probe_record_names_exactly_the_fixture_the_probe_ran_on()
    {
        // Guards the other direction: a second workbook added to the fixture directory and probed
        // without being recorded, or a recorded path that no longer exists.
        // Repo-relative, because that is the form the record's table states and HashRow captures.
        string[] committed =
        [
            .. Directory
                .EnumerateFiles(RepoPaths.Fixture(CfFixtures.DataBarClassicDefaults), "*.xlsx")
                .Select(static path =>
                    $"spec/fixtures/{CfFixtures.DataBarClassicDefaults}/{Path.GetFileName(path)}")
                .Order(StringComparer.Ordinal),
        ];

        RecordedHashes().Keys.Order(StringComparer.Ordinal).ShouldBe(committed);
    }

    [Fact]
    public void FS_04_1s_classic_default_column_states_what_the_reader_produces()
    {
        // The double entry. FS-04 §1's table is the normative statement; ReadDataBar is the
        // implementation; the probe record is the evidence. All three have to agree, and the two
        // that a future edit is most likely to separate are the first two.
        string section = ClassicDefaultTable(Doc(Fs04));
        DataBarSpec bar = Bar();

        foreach ((string attribute, string token, string _, Func<DataBarSpec, bool> holds) in ClassicDefaults)
        {
            string row = Array.Find(
                    section.Split('\n'),
                    line => line.TrimStart().StartsWith("| `" + attribute + "`", StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"FS-04 §1's classic table has no row for {attribute}.");

            // The classic default is the row's second cell; the third is the x14 value, kept only
            // for contrast, and matching against the whole row would let the two swap unnoticed.
            string classic = row.Split('|')[2];
            classic.ShouldContain(token, Case.Sensitive, attribute);
            holds(bar).ShouldBeTrue($"{attribute}: FS-04 §1 states {token}, the reader disagrees.");
        }
    }

    [Fact]
    public void FS_04_1s_x14_contrast_column_is_stated_cell_by_cell()
    {
        // The table's third column was the one leg of this trail nothing held. The double entry
        // above reads the row's SECOND cell deliberately — matching the whole row would let the two
        // columns swap unnoticed — so the x14 cells stayed free prose. Pinned here, they cannot
        // drift into agreeing with the classic column and quietly make the test below vacuous.
        string section = ClassicDefaultTable(Doc(Fs04));

        foreach ((string attribute, string cell, Func<DataBarSpec, bool> _) in X14Defaults)
        {
            // Exact, not `ShouldContain`: these cells are single tokens, and `0` is a substring of
            // every other number the column could grow.
            X14Cell(section, attribute).ShouldBe(cell, attribute);
        }

        // §1 gives `@border` no x14 value to compare — that absence is itself the statement, and it
        // is why the classic column's 0 is the only default the FS states for it anywhere.
        X14Cell(section, "@border").ShouldContain("none stated", Case.Sensitive);
    }

    [Fact]
    public void The_x14_reader_materialises_none_of_the_contrast_column()
    {
        // What changed with FS-04 §1's twin merge, and the reason it had to. §1's override turns on
        // which attributes the x14 element STATES — "an attribute the x14 element omits overrides
        // nothing" — so the reader that wrote this column's values onto an element that stated
        // none of them made an absent attribute indistinguishable from an explicit one. For the two
        // rows below that DIVERGE from the classic column, the difference is visible on the page:
        // an axis line and sRGB(255,0,0) negatives where §5.9 otherwise draws plain leading-edge
        // bars in the positive colour.
        CfDataBarExtension x14 = X14BarStatingNothing();

        x14.Gradient.ShouldBeNull();
        x14.Border.ShouldBeNull();
        x14.Direction.ShouldBeNull();
        x14.AxisPosition.ShouldBeNull();
        x14.NegativeBarColorSameAsPositive.ShouldBeNull();

        // The sixth flag is deliberately NOT nullable, and its own default is the one §1's merge
        // applies where no twin states it — so an explicit 1 and an absent attribute resolve alike
        // and statedness carries no information for it. Asserted, so the asymmetry is a decision
        // and not an oversight.
        x14.NegativeBarBorderColorSameAsPositive.ShouldBeTrue();
    }

    [Fact]
    public void Exactly_two_of_the_five_diverge_from_the_x14_default_and_FS_04_1_says_two()
    {
        // §1's lead-in states the count in prose — "not the x14 defaults, two of which Excel does
        // not apply here" — and that number is the whole reason this WI changed code rather than
        // only documentation. Computed from the classic reader against the FS's own third column
        // (pinned cell by cell above), so the prose, the two columns and the parse cannot drift
        // apart: this is the count pinned the way the read-out-path count and the colour count
        // already are.
        DataBarSpec classic = Bar();

        (string Attribute, bool Diverges)[] compared =
        [
            .. X14Defaults.Select(entry => (entry.Attribute, !entry.ClassicAgrees(classic))),
        ];

        // Named, not counted: which two diverge is the fact §1's merge acts on. Both are nullable
        // on CfDataBarExtension now, for exactly the reason MinLength and MaxLength always were —
        // an omitted x14 attribute must not override what the classic element resolved to.
        compared.Where(static entry => entry.Diverges).Select(static entry => entry.Attribute)
            .ShouldBe(["@axisPosition", "@negativeBarColorSameAsPositive"]);

        // `@border` is the fifth row and is not in the comparison at all: §1 gives it no x14 value,
        // so there is nothing for the classic column to diverge from.
        compared.Length.ShouldBe(4);

        ClassicDefaultTable(Doc(Fs04))
            .ShouldContain("two of which Excel does not apply here", Case.Sensitive);
    }

    [Fact]
    public void DataBarSpecs_own_documentation_states_the_same_classic_defaults()
    {
        // The third leg. Round 1 review caught this type's <remarks> still describing the PRE-probe
        // reading after ReadDataBar and FS-04 §1 had both been corrected — and nothing failed,
        // because the double entry above binds only those two. DataBarSpec is public and
        // GenerateDocumentationFile is on repo-wide, so that paragraph is the consumer-facing
        // description of the type and the first place an implementer of §5.9 will look.
        //
        // Asserted by PRESENCE of the right values, not absence of the wrong ones: the same
        // paragraph deliberately names `axisPosition automatic` and
        // `negativeBarColorSameAsPositive 0` to say Excel does NOT apply them, so a
        // ShouldNotContain would fire on correct prose.
        string remarks = DataBarSpecRemarks();

        foreach ((string attribute, string _, string docToken, Func<DataBarSpec, bool> holds) in ClassicDefaults)
        {
            remarks.ShouldContain(docToken, Case.Sensitive, attribute);
            holds(Bar()).ShouldBeTrue($"{attribute}: DataBarSpec's docs state {docToken}, the reader disagrees.");
        }

        // Open 9 is settled, and the docs must not still be telling a reader to wait for it.
        remarks.ShouldContain("FS-04 Open 9", Case.Sensitive);
        remarks.ShouldContain("resolved", Case.Insensitive);
        remarks.ShouldNotContain("Until that is settled", Case.Insensitive);

        // The count moved twice. §1's classic default column supplies five of the class, and
        // RE-151 then grew the class itself to ten: NegativeBorderSameAsPositive and
        // NegativeBorderColor joined it after this probe ran, on the x14 reading the probe did not
        // measure. Both halves are pinned, so the paragraph cannot drift back to describing the
        // whole class as probed.
        remarks.ShouldContain("Ten of these members", Case.Sensitive);
        remarks.ShouldContain("For five of them", Case.Sensitive);
    }

    [Fact]
    public void The_four_x14_colours_are_declared_unset_by_the_FS_and_left_null_by_the_reader()
    {
        // Same double entry for the members the table deliberately does not carry a value for.
        // FOUR, not three: RE-151 added `NegativeBorderColor` to the no-classic-source class after
        // this probe ran. Round 5 review caught the count going stale in two prose sites while this
        // loop — the thing that could have failed on it — still enumerated three, so §1's table
        // could have dropped the fourth name with nothing noticing.
        DataBarSpec bar = Bar();
        string table = ClassicDefaultTable(Doc(Fs04));

        foreach (string colour in new[]
        {
            "x14:borderColor", "x14:negativeFillColor", "x14:negativeBorderColor", "x14:axisColor",
        })
        {
            table.ShouldContain(colour, Case.Sensitive);
        }

        table.ShouldContain("**unset**", Case.Sensitive);
        bar.BorderColor.ShouldBeNull();
        bar.NegativeFill.ShouldBeNull();
        bar.NegativeBorderColor.ShouldBeNull();
        bar.AxisColor.ShouldBeNull();
    }

    [Fact(Skip = Unpublished)]
    public void The_trail_claims_exactly_the_two_read_out_paths_the_probe_actually_has()
    {
        // Review round 1 caught the trail claiming THREE read-out paths when the third — a raster
        // of Excel's screen render — produced blank images: the driver reported success by byte
        // count, and a blank export is a valid PNG of the right size. The count is normative (FS-04
        // §1's evidence line and Open-9 row both state it) and the artefacts it describes live under
        // gitignored `oracle-output/`, so no gate could ever see them. Pinning the number is what
        // can be gated: the FS and the record cannot drift apart, and re-inflating the claim without
        // a path to back it fails here.
        string record = Doc(ProbeRecord);
        string fs04 = Doc(Fs04);

        record.ShouldContain("## 3. Two read-out paths", Case.Sensitive);
        record.ShouldNotContain("Three read-out paths", Case.Insensitive);
        fs04.ShouldNotContain("Three independent read-out paths", Case.Insensitive);

        // Both places FS-04 states the count, and both must agree with the record.
        fs04.Split('\n')
            .Where(static line => line.Contains("independent read-out paths", StringComparison.Ordinal))
            .ShouldAllBe(line => line.Contains("Two", StringComparison.Ordinal));

        // Section 3's numbered list IS the enumeration of paths, so it has to be exactly as long as
        // the count claims.
        string paths = Section(record, "## 3. Two read-out paths", "### 3.1");
        NumberedPath.Count(paths).ShouldBe(2, "§3 must enumerate exactly the paths it claims.");

        // The concrete regression: §5's evidence column cited `raster` on four of the five rows.
        // Scoped to that table, because §3.5 legitimately discusses the raster at length.
        Section(record, "## 5. The five readings", "## 6.")
            .ShouldNotContain("raster", Case.Insensitive);
    }

    [Fact]
    public void Every_document_in_the_trail_states_the_same_observed_build()
    {
        // No pinned-channel re-baseline has been run (FS-13 §2.4), so every claim here is
        // build-scoped. A document that dropped or changed the build would be over-claiming.
        // The probe record itself is unpublished; the FS is the document in the tree that cites it.
        Doc(Fs04).ShouldContain(ObservedBuild, Case.Sensitive);
    }

    [Fact]
    public void The_trail_cross_references_resolve_to_files_that_exist()
    {
        // A citation to a moved or renamed artefact is how an evidence trail rots quietly. The
        // record, the FS, the fixture README and the driver all point at each other. The record is
        // unpublished, so only the FS and the README are scanned here.
        foreach (string document in new[] { Fs04, FixtureReadme })
        {
            string text = Doc(document);
            foreach (Match citation in Citation.Matches(text))
            {
                File.Exists(RepoFile(citation.Value)).ShouldBeTrue($"{document} cites {citation.Value}");
            }
        }

        // Named rather than pattern-matched: the whole point of committing the driver is that the
        // record's "Reproducing" section is runnable, so its absence must fail loudly.
        File.Exists(RepoFile(Driver)).ShouldBeTrue(Driver);
        Doc(Fs04).ShouldContain(ProbeRecord, Case.Sensitive);
    }

    [Fact]
    public void FS_04s_open_decision_9_is_marked_resolved_and_keeps_its_evidence()
    {
        // The row is struck through rather than deleted, so the reversal stays visible: two of the
        // five values shipped wrong before the probe, and a reader of the FS should be able to see
        // that without going through git history.
        string row = Array.Find(
                Doc(Fs04).Split('\n'),
                static line => line.StartsWith("| 9 |", StringComparison.Ordinal))
            ?? throw new InvalidOperationException("FS-04 has no open-decision row 9.");

        row.ShouldContain("~~", Case.Sensitive);
        row.ShouldContain("**Resolved**", Case.Sensitive);
        row.ShouldContain(ProbeRecord, Case.Sensitive);
        row.ShouldContain(Driver, Case.Sensitive);
    }

    /// <summary>
    /// Citations this trail makes to repo artefacts. Deliberately excludes <c>oracle-output/</c>,
    /// which <c>.gitignore</c> keeps out of the tree (FS-13), so those paths are not assertable.
    /// </summary>
    private static readonly Regex Citation = new(
        @"spec/fixtures/[A-Za-z0-9._/-]+\.(?:xlsx|md)|tools/oracle-probe/[A-Za-z0-9._-]+\.(?:ps1|md)",
        RegexOptions.None);

    /// <summary>
    /// FS-04 §1's classic-default block: the bullet that introduces it through the paragraph that
    /// cites the probe. Sliced rather than regexed whole so a row added to the table is included.
    /// </summary>
    private static string ClassicDefaultTable(string fs04)
    {
        int start = fs04.IndexOf("**Classic `dataBar` defaults", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, "FS-04 §1 has no classic dataBar default column.");
        int end = fs04.IndexOf("- All `<color>` elements", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start);
        return fs04[start..end];
    }

    /// <summary>
    /// <c>DataBarSpec</c>'s <c>&lt;remarks&gt;</c> block, with the <c>///</c> prefixes stripped and
    /// whitespace collapsed. Normalised so the assertions survive a re-wrap of the comment: the
    /// tokens they look for span a line break today, and a reflow must not read as a value change.
    /// Scoped to the block immediately preceding the declaration, because
    /// <c>CfDataBarExtension</c>'s docs in the same file legitimately describe the x14 defaults.
    /// </summary>
    private static string DataBarSpecRemarks()
    {
        string source = Doc("src/Rendlio.Model/ConditionalFormatting.cs");
        int declaration = source.IndexOf("public sealed record DataBarSpec(", StringComparison.Ordinal);
        declaration.ShouldBeGreaterThan(-1, "ConditionalFormatting.cs no longer declares DataBarSpec.");

        int open = source.LastIndexOf("<remarks>", declaration, StringComparison.Ordinal);
        open.ShouldBeGreaterThan(-1, "DataBarSpec has no <remarks> block.");
        int close = source.IndexOf("</remarks>", open, StringComparison.Ordinal);
        close.ShouldBeInRange(open, declaration);

        return WhitespaceRun.Replace(source[open..close].Replace("///", " ", StringComparison.Ordinal), " ");
    }

    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.None);

    /// <summary>A top-level numbered list item — one read-out path in the record's §3.</summary>
    private static readonly Regex NumberedPath = new(
        @"^\d+\. \*\*", RegexOptions.Multiline);

    /// <summary>
    /// The slice of a document between two markers. Both must be present and in order, so a
    /// renamed heading fails loudly instead of silently matching an empty span — which would make
    /// every "does not contain" assertion over it vacuous.
    /// </summary>
    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThan(-1, $"marker not found: {from}");
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, $"marker not found after '{from}': {to}");
        return document[start..end];
    }

    /// <summary>
    /// The classic-default table's third cell for an attribute, trimmed. Throws rather than
    /// returning empty when the row is missing, so a renamed attribute fails loudly instead of
    /// making the comparison vacuous.
    /// </summary>
    /// <exception cref="InvalidOperationException">The table has no row for the attribute.</exception>
    private static string X14Cell(string section, string attribute)
    {
        string row = Array.Find(
                section.Split('\n'),
                line => line.TrimStart().StartsWith("| `" + attribute + "`", StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"FS-04 §1's classic table has no row for {attribute}.");

        string[] cells = row.Split('|');
        cells.Length.ShouldBeGreaterThan(3, attribute);
        return cells[3].Trim();
    }

    /// <summary>
    /// An <c>x14:dataBar</c> that states no attribute at all — the element §1's x14 default column
    /// describes. Built here rather than shared with
    /// <c>ConditionalFormattingReaderTests</c>: that class owns the x14 read's own contract, this
    /// one owns the FS-to-reader pairing, and the markup is one line.
    /// </summary>
    private static CfDataBarExtension X14BarStatingNothing()
    {
        // `$$` so the twin id's own braces are content: raw strings do not escape a brace by
        // doubling it, they change how many consecutive braces open a hole.
        WorksheetRunResult run = WorksheetRun.Build(TestPackage.WithWorksheetBody(string.Create(
            CultureInfo.InvariantCulture,
            $$"""<sheetData/><extLst><ext uri="{{ConditionalFormattingReader.X14ConditionalFormattingUri}}" xmlns:x14="{{OoxmlNamespaces.SpreadsheetMlX14}}" xmlns:xm="{{OoxmlNamespaces.ExcelMonikers}}"><x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{Z}"><x14:dataBar/></x14:cfRule><xm:sqref>A1:A2</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst>""")));

        return run.Only.Sheet.ConditionalFormattingExtensions.ShouldHaveSingleItem()
            .DataBar.ShouldNotBeNull();
    }

    private static DataBarSpec Bar() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(CfFixtures.DataBarClassicDefaults))
            .Only.Sheet.ConditionalFormatting[0].Rules[0].DataBar.ShouldNotBeNull();

    private static Dictionary<string, string> RecordedHashes()
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in HashRow.Matches(Doc(ProbeRecord)))
        {
            hashes.Add(row.Groups["path"].Value, row.Groups["sha"].Value);
        }

        return hashes;
    }

    private static string RepoFile(string relative) =>
        Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static string Doc(string relative) => File.ReadAllText(RepoFile(relative));

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
