using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The RE-1241 picture probe — its inputs held to the record of the bytes desktop Excel was asked
/// to draw, and its record held to its own arithmetic.
/// </summary>
/// <remarks>
/// <para>
/// The probe's rasters are written into the git-ignored <c>oracle-output/</c> by a PowerShell
/// driver, so the only durable evidence that an input exists is the driver and the only evidence
/// about what Excel did with it is a SHA-256 in the record beside a reading. This class is the
/// double entry between the two: the driver has to write exactly the rasters the record states a
/// hash for, and — when the outputs happen to be on the machine running the suite — those rasters
/// have to hash to what the record says. Without it a regenerated input would silently stop being
/// the file the record describes, which is the failure the FS-01 front actually had when its probe
/// drivers were lost (<c>docs/internal/oracle-probes/FS-01-open-1-6-7-9.md</c> §7). The same double
/// entry runs over the driver's construct list, because the record's sheet total, its page total and
/// its per-construct table are all counted off it and none of them is derivable from anything else.
/// </para>
/// <para>
/// The second half is the part that earns its place every run. The record does not only list what
/// was measured; it states three RULES derived from those measurements — a 16-bit reduction, a
/// grayscale luma and a washout transfer — and each is asserted here against the record's own
/// measured table. A rule edited without its evidence, or a measurement edited without its rule,
/// fails with the row in the message. Nothing here reads the engine: FS-03 §14 has no
/// implementation of any of this yet, and an assertion on the engine's output would be an
/// unmeasured reading arriving as a fixture by another door.
/// </para>
/// </remarks>
public sealed class Fs03PictureProbeTests
{
    private const string Record = "docs/internal/oracle-probes/FS-03-pictures.md";
    private const string Driver = "tools/oracle-probe/fs03-pictures.ps1";
    private const string Census = "tools/corpus-mirror/picture-transform-census.ps1";

    /// <summary>Where the driver writes its rasters, relative to the repository root.</summary>
    private const string OutputDirectory = "oracle-output/FS-03-pictures/src";

    /// <summary>
    /// The three modules that publish this record's measurements as normative text. Each states a
    /// rule the record derived, and none of the three is re-derivable from the others.
    /// </summary>
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";

    /// <inheritdoc cref="Fs01"/>
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <inheritdoc cref="Fs01"/>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>
    /// The one file under <c>src/</c> this record reaches. FS-07 §6 row 3's reduction is what
    /// <c>PngDecoder.Decode</c>'s remarks cite, and those remarks restate the record's arithmetic
    /// rather than pointing at it — so the restatement is a fourth copy to hold. Read as text, not
    /// referenced as a type: <c>Rendlio.Ir</c> is not this assembly's to depend on, and what is
    /// asserted here is the sentence, never the behaviour.
    /// </summary>
    private const string Decoder = "src/Rendlio.Ir/PngDecoder.cs";

    /// <summary>One row of §2.1's input table: the file name, its byte length and its digest.</summary>
    private static readonly Regex InputRow = new(
        @"^\| `(?<name>[a-z0-9.-]+)` \| (?<bytes>[0-9]+) \| `(?<sha>[0-9a-f]{64})` \|$",
        RegexOptions.Multiline);

    /// <summary>
    /// Every <c>-Path (Join-Path $SrcDir '…')</c> in the driver — the rasters it actually writes,
    /// read out of the script rather than listed here, so the list cannot drift from the code.
    /// </summary>
    private static readonly Regex DriverRaster = new(
        @"-Path \(Join-Path \$SrcDir '(?<name>[a-z0-9.-]+)'\)",
        RegexOptions.None);

    /// <summary>
    /// Every entry of the driver's <c>transforms</c> construct list — one worksheet each, and so one
    /// PDF page each. <c>New-RecolourWorkbook</c>'s entries carry <c>ColorType</c> and the workbook
    /// list carries <c>Build</c>, so <c>Label</c> selects this one list and no other.
    /// </summary>
    private static readonly Regex DriverConstruct = new(
        @"@\{ Id = '(?<id>[A-Za-z0-9-]+)'; Label = ",
        RegexOptions.None);

    /// <summary>One row of §6.1's 16-bit reduction table.</summary>
    private static readonly Regex ReductionRow = new(
        @"^\| `0x(?<sample>[0-9A-F]{4})` \| `?(?<truncated>[0-9a-f]{2})`? \| `?(?<rounded>[0-9a-f]{2})`? \| \*?\*?`(?<measured>[0-9a-f]{2})`\*?\*? \|$",
        RegexOptions.Multiline);

    /// <summary>One row of §5.1's grayscale table.</summary>
    private static readonly Regex GrayscaleRow = new(
        @"^\| `(?<hex>[0-9a-f]{6})` = \((?<r>[0-9]+), (?<g>[0-9]+), (?<b>[0-9]+)\) \| (?<sum>[0-9  ]+) \| (?<derived>[0-9]+) \| \*\*(?<measured>[0-9]+)\*\* \|$",
        RegexOptions.Multiline);

    [Fact]
    public void The_record_states_a_hash_for_every_raster_the_driver_writes()
    {
        string[] written = [.. DriverRaster.Matches(RepoPaths.Text(Driver))
            .Cast<Match>()
            .Select(static match => match.Groups["name"].Value)
            .Distinct()
            .Order(StringComparer.Ordinal)];

        // Ten rasters, from four builders: `Write-Png` writes seven, and the GIF and the two JPEGs
        // have their own functions. All ten are reachable by the pattern above because every
        // builder takes the destination the same way, which is why nothing is listed here — a
        // literal list would be a third copy for the other two to drift from.
        written.Length.ShouldBe(
            10,
            "fs03-pictures.ps1 no longer writes ten rasters. Add or remove the row in §2.1 of the "
                + "probe record in the same change, or the record describes a different probe.");

        string[] expected = written;
        string[] stated = [.. InputRow.Matches(RepoPaths.Text(Record))
            .Cast<Match>()
            .Select(static match => match.Groups["name"].Value)
            .Order(StringComparer.Ordinal)];

        stated.ShouldBe(
            expected,
            "§2.1 of the probe record and fs03-pictures.ps1 disagree about which rasters the probe "
                + "writes. Every input the driver produces needs a row with its bytes and digest, "
                + "and a row with no builder behind it describes a file nobody can reproduce.");
    }

    [Fact]
    public void The_records_sheet_counts_are_the_drivers_own_construct_list()
    {
        string[] constructs = [.. DriverConstruct.Matches(RepoPaths.Text(Driver))
            .Cast<Match>()
            .Select(static match => match.Groups["id"].Value)];

        // One worksheet per entry, `control` included: New-TransformsWorkbook walks this list and
        // names a sheet after each id, so the list IS the workbook's sheet count. The number is
        // stated here for the same reason the raster count above is — a driver that grew a construct
        // while the record kept its old total is a record describing a probe nobody ran, and §1's
        // XObject ratio, §2's sheet and page totals and §3's table are all counted off this one list.
        constructs.Length.ShouldBe(
            17,
            "fs03-pictures.ps1 no longer builds seventeen transform sheets. §1's ratio, §2's totals "
                + "and §3's per-construct table are all counted off this list, so they move with it "
                + "or they describe a probe that was not run.");

        Section("## 2. ", "### 2.1 ").ShouldContain(
            $"| `transforms.xlsx` | {constructs.Length} |",
            customMessage: "§2's workbook table gives transforms.xlsx a sheet count the driver does not build. "
                + "That row is the term §2's own sheet and page totals are summed from.");

        string markup = Section("## 3. ", "## 4. ");
        foreach (string id in constructs)
        {
            markup.ShouldContain(
                $"| `{id}` |",
                customMessage: $"§3 has no row for the driver's '{id}' sheet, so the markup Excel's writer "
                    + "emitted for that construct is recorded nowhere.");
        }

        markup
            .Split('\n')
            .Count(static line => line.StartsWith("| `", StringComparison.Ordinal))
            .ShouldBe(
                constructs.Length,
                "§3's per-construct table and the driver's construct list are different lengths, so "
                    + "the record states markup for a sheet nobody builds.");
    }

    [Fact]
    public void The_stated_hashes_are_the_rasters_hashes_when_the_outputs_are_on_this_machine()
    {
        string directory = RepoPaths.File(OutputDirectory);
        if (!Directory.Exists(directory))
        {
            // The ordinary case on a machine that has not run the probe. What is asserted instead
            // is what keeps the tier a tier: the directory the rasters land in is git-ignored, so a
            // probe input cannot become a committed artefact by accident (FS-13: oracle output is
            // never committed).
            RepoPaths.Lines(".gitignore").ShouldContain(
                "oracle-output/",
                customMessage: "oracle-output/ is no longer git-ignored, so a probe raster written there would be "
                    + "committed — the one thing FS-13 keeps that tree out of the repository for.");
            return;
        }

        foreach (Match row in InputRow.Matches(RepoPaths.Text(Record)).Cast<Match>())
        {
            string name = row.Groups["name"].Value;
            string path = Path.Combine(directory, name);
            if (!File.Exists(path))
            {
                continue;   // a partial run of the driver is not this test's failure to report
            }

            byte[] bytes = File.ReadAllBytes(path);
            Convert.ToHexStringLower(SHA256.HashData(bytes)).ShouldBe(
                row.Groups["sha"].Value,
                $"{name} on disk is not the file §2.1 of the probe record describes. Either the "
                    + "driver changed and the record's readings are about a different input, or "
                    + "the framework's deflate moved — §2.1 names the SDK its hashes were taken "
                    + "under for exactly that reason.");

            bytes.Length.ShouldBe(
                int.Parse(row.Groups["bytes"].Value, CultureInfo.InvariantCulture),
                $"{name}'s byte length disagrees with §2.1.");
        }
    }

    [Fact]
    public void The_16_bit_reduction_table_is_arithmetic_and_says_truncation()
    {
        Match[] rows = [.. ReductionRow.Matches(Section("## 6.1 ", "### 6.2 ")).Cast<Match>()];
        rows.Length.ShouldBe(8, "§6.1 states eight 16-bit samples; the table parsed differently.");

        int discriminators = 0;
        foreach (Match row in rows)
        {
            int sample = int.Parse(row.Groups["sample"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int truncated = Truncated(sample);
            int rounded = Rounded(sample);

            truncated.ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["truncated"].Value,
                $"§6.1's 'truncated' column is wrong for 0x{row.Groups["sample"].Value}.");
            rounded.ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["rounded"].Value,
                $"§6.1's 'rounded' column is wrong for 0x{row.Groups["sample"].Value}.");

            // The claim the record makes: every measured value is the TRUNCATION.
            row.Groups["measured"].Value.ShouldBe(
                truncated.ToString("x2", CultureInfo.InvariantCulture),
                $"§6.1's measured value for 0x{row.Groups["sample"].Value} is not the truncation, "
                    + "so FS-07 §6 row 3's rule no longer follows from the table under it.");

            if (truncated != rounded)
            {
                discriminators++;
            }
        }

        discriminators.ShouldBe(
            3,
            "§6.1's table only means something because some of its samples SEPARATE truncation "
                + "from rounding. Three of the eight do; a table where none did would be consistent "
                + "with either rule and would settle nothing.");
    }

    [Fact]
    public void The_grayscale_rule_reproduces_every_measurement_the_record_lists()
    {
        Match[] rows = [.. GrayscaleRow.Matches(Section("### 5.1 ", "### 5.2 ")).Cast<Match>()];
        rows.Length.ShouldBe(5, "§5.1 states five exact grayscale readings; the table parsed differently.");

        foreach (Match row in rows)
        {
            int red = int.Parse(row.Groups["r"].Value, CultureInfo.InvariantCulture);
            int green = int.Parse(row.Groups["g"].Value, CultureInfo.InvariantCulture);
            int blue = int.Parse(row.Groups["b"].Value, CultureInfo.InvariantCulture);

            int weighted = (54 * red) + (183 * green) + (18 * blue);
            int grey = (weighted + 128) >> 8;

            // The record prints the intermediate sum with a non-breaking thin space as the group
            // separator; strip anything that is not a digit before comparing.
            string printedSum = new([.. row.Groups["sum"].Value.Where(char.IsDigit)]);
            printedSum.ShouldBe(
                weighted.ToString(CultureInfo.InvariantCulture),
                $"§5.1's weighted sum for {row.Groups["hex"].Value} is not 54R + 183G + 18B.");

            grey.ToString(CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["derived"].Value,
                $"§5.1's derived column for {row.Groups["hex"].Value} is not (sum + 128) >> 8.");

            grey.ToString(CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["measured"].Value,
                $"§5.1's rule does not reproduce its own measurement for {row.Groups["hex"].Value}. "
                    + "The rule is the thing FS-03 §14 cites; a row it misses retires it.");
        }
    }

    [Fact]
    public void The_bilevel_crossing_is_where_the_record_says_the_green_coefficient_puts_it()
    {
        // §5.2's whole strength is that a two-valued output brackets a coefficient to one level.
        // 183 is the only multiplier that puts the first white sample at green 179, and this
        // asserts that rather than restating it — the three candidates and their crossings.
        static int First(int coefficient)
        {
            for (int value = 0; value <= 255; value++)
            {
                if (((coefficient * value) + 128) >> 8 >= 128)
                {
                    return value;
                }
            }

            return -1;
        }

        First(183).ShouldBe(179, "the recorded crossing is 178 black / 179 white.");
        First(182).ShouldBe(180, "182 would have put the crossing one level later than measured.");
        First(184).ShouldBe(178, "184 would have put the crossing one level earlier than measured.");

        // And the two channels the scan showed never crossing, which is what excludes BT.601's
        // 0.299/0.587/0.114 — a red coefficient of 76 would cross at 255 and the row would not be
        // black all the way across.
        First(54).ShouldBe(-1, "pure red never reached the threshold in the recorded scan.");
        First(18).ShouldBe(-1, "pure blue never reached the threshold in the recorded scan.");

        Section("### 5.2 ", "### 5.3 ").ShouldContain(
            "178",
            customMessage: "§5.2 no longer states the crossing its coefficient is read from.");
    }

    [Fact]
    public void The_washout_affine_reproduces_the_recorded_scan()
    {
        // "## 6. " and not "---": every markdown table in the section has a `|---|` separator
        // row, so a bare "---" ends the slice before the scan the test came for.
        string section = Section("### 5.3 ", "## 6. ");

        int[] inputs = ParseRow(section, "| in |");
        int[] measured = ParseRow(section, "| decimal |");

        inputs.Length.ShouldBe(14, "§5.3's scan states fourteen columns.");
        measured.Length.ShouldBe(inputs.Length, "§5.3's two rows are different lengths.");

        for (int i = 0; i < inputs.Length; i++)
        {
            int predicted = Math.Min(
                255,
                (int)Math.Round((0.300 * inputs[i]) + 204.8, MidpointRounding.AwayFromZero));

            predicted.ShouldBe(
                measured[i],
                $"§5.3's affine misses its own measurement at input {inputs[i]}. The slope and the "
                    + "intercept are what FS-03 §14 cites; a column the affine misses retires it.");
        }

        // The clamp has to be reached by the scan, or "clamped to 255" is an untested clause.
        measured.ShouldContain(255, customMessage: "§5.3's scan never reaches the clamp it claims.");
    }

    [Fact]
    public void The_census_counts_the_record_quotes_are_the_scripts_own_counters()
    {
        string script = RepoPaths.Text(Census);
        string section = Section("## 8. ", "## 9. ");

        // Each construct the census counts has to be a counter the script actually maintains,
        // named the same way. §8's numbers decide the follow-up's tier, so a row naming a counter
        // that does not exist is a number nobody produced.
        foreach (string counter in new[] { "srcRect", "flipH", "flipV", "tile", "alphaModFix", "hidden" })
        {
            script.ShouldContain(
                $"'{counter}'",
                customMessage: $"the census script has no '{counter}' counter, which §8 of the record quotes.");
        }

        section.ShouldContain(
            "Markup only",
            customMessage: "§8 no longer says what the census does and does not measure. It reads no Excel and "
                + "renders nothing, so its counts are facts about files and not evidence of what "
                + "Excel draws — the distinction FS-13 §2 exists to keep.");
    }

    [Fact]
    public void The_record_states_the_rig_is_not_qualified()
    {
        // The one sentence a reader downstream most needs and is most likely to lose in an edit.
        // `docs/ops/oracle-rig.md` registers the machine and explicitly does not qualify it, and a
        // record that dropped the caveat would read as a baseline.
        string text = RepoPaths.Text(Record);
        text.ShouldContain(
            "REGISTERED and NOT QUALIFIED",
            customMessage: "the probe record no longer carries the rig's status, so its readings read as a "
                + "qualified baseline. docs/ops/oracle-rig.md says registered is not qualified.");
        text.ShouldContain(
            "16.0 build 20326",
            customMessage: "the probe record no longer names the Excel build its readings came from.");
    }

    /// <summary>
    /// FS-03 §14.1's grayscale rule as the FS itself spells it — read out of the normative text
    /// rather than restated here, because a coefficient this class declared would be a second copy
    /// for the FS to drift from, and that drift is exactly what nothing else can see.
    /// </summary>
    private static readonly Regex FsGrayscaleRule = new(
        @"`grey = \((?<r>[0-9]+)\D+R \+ (?<g>[0-9]+)\D+G \+ (?<b>[0-9]+)\D+B \+ (?<bias>[0-9]+)\) >> (?<shift>[0-9]+)`",
        RegexOptions.None);

    /// <summary>
    /// FS-03 §14.1's two Washout constants, in the <c>a:lum</c> row's own words. The fractional part
    /// is matched explicitly rather than as a character class: <c>K</c> ends the sentence, and a
    /// class holding the dot swallows the full stop after it.
    /// </summary>
    private static readonly Regex FsWashoutRule = new(
        @"the slope is (?<slope>[0-9]+(?:\.[0-9]+)?) and `K` is (?<k>[0-9]+(?:\.[0-9]+)?)",
        RegexOptions.None);

    /// <summary>FS-07 §6 row 3's reduction rule, with the candidate it rejects.</summary>
    private static readonly Regex FsReductionRule = new(
        @"`out = v16 >> (?<shift>[0-9]+)`, not `round\(v16 / (?<divisor>[0-9]+)\)`",
        RegexOptions.None);

    /// <summary>One row of §9.4's inventory: <c>| FS-03 **OPEN-54** (new) | … |</c>.</summary>
    private static readonly Regex StaysOpenRow = new(
        @"^\| FS-(?<module>[0-9]{2}) \*\*OPEN-(?<id>[0-9]+)\*\*(?<isNew> \(new\))? \|",
        RegexOptions.Multiline);

    /// <summary>
    /// §9.3's disposition parentheticals — <c>(OPEN-50, struck)</c>, and the arm-qualified
    /// <c>(OPEN-52 (i), struck)</c>.
    /// </summary>
    private static readonly Regex StruckClaim = new(
        @"OPEN-(?<id>[0-9]+)(?: \((?<arm>[iv]+)\))?, struck",
        RegexOptions.None);

    [Fact]
    public void The_grayscale_rule_FS_03_publishes_reproduces_the_records_measurements()
    {
        Match rule = FsGrayscaleRule.Match(RepoPaths.Text(Fs03));
        rule.Success.ShouldBeTrue(
            "FS-03 §14.1's recolour table no longer spells its grayscale rule as an expression this "
                + "can evaluate. That row is §5.1 of the record published as normative text, and the "
                + "assertion below is the only thing holding the two together.");

        int red = Number(rule, "r");
        int green = Number(rule, "g");
        int blue = Number(rule, "b");
        int bias = Number(rule, "bias");
        int shift = Number(rule, "shift");

        Match[] rows = [.. GrayscaleRow.Matches(Section("### 5.1 ", "### 5.2 ")).Cast<Match>()];
        rows.Length.ShouldBe(5, "§5.1 states five exact grayscale readings; the table parsed differently.");

        foreach (Match row in rows)
        {
            int weighted = (red * Number(row, "r")) + (green * Number(row, "g")) + (blue * Number(row, "b"));

            ((weighted + bias) >> shift).ToString(CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["measured"].Value,
                "FS-03 §14.1's published rule does not reproduce the record's measurement for "
                    + $"{row.Groups["hex"].Value}. The FS states the coefficients the oracle was read "
                    + "from; when one side moves alone the FS cites evidence for a rule it no longer "
                    + "states.");
        }
    }

    [Fact]
    public void The_washout_affine_FS_03_publishes_reproduces_the_records_scan()
    {
        Match rule = FsWashoutRule.Match(RepoPaths.Text(Fs03));
        rule.Success.ShouldBeTrue(
            "FS-03 §14.1's `a:lum` row no longer states the slope and the intercept it publishes for "
                + "Washout, which is what §5.3 of the record measured.");

        double slope = double.Parse(rule.Groups["slope"].Value, CultureInfo.InvariantCulture);
        double intercept = double.Parse(rule.Groups["k"].Value, CultureInfo.InvariantCulture);

        string section = Section("### 5.3 ", "## 6. ");
        int[] inputs = ParseRow(section, "| in |");
        int[] measured = ParseRow(section, "| decimal |");
        measured.Length.ShouldBe(inputs.Length, "§5.3's two rows are different lengths.");

        for (int i = 0; i < inputs.Length; i++)
        {
            int predicted = Math.Min(
                255,
                (int)Math.Round((slope * inputs[i]) + intercept, MidpointRounding.AwayFromZero));

            predicted.ShouldBe(
                measured[i],
                "FS-03 §14.1's published affine misses the record's own measurement at input "
                    + $"{inputs[i]}. The slope and the intercept the FS prints are the ones §5.3 was "
                    + "read from, and nothing else compares the two.");
        }
    }

    [Fact]
    public void The_reduction_rule_FS_07_publishes_is_the_one_the_record_measured()
    {
        Match rule = FsReductionRule.Match(RepoPaths.Text(Fs07));
        rule.Success.ShouldBeTrue(
            "FS-07 §6 row 3 no longer states its reduction as the shift with the rejected division "
                + "beside it. Naming the loser is half of what that row is for — §6.1 of the record "
                + "exists because the two candidates disagree, and a row stating only the winner "
                + "reads as an implementation detail rather than as a measured rule.");

        int shift = Number(rule, "shift");
        Number(rule, "divisor").ShouldBe(
            257,
            "§6.1 separates the shift from `round(v16 / 257)`; a row rejecting a different divisor is "
                + "not the comparison the record made.");

        Match[] rows = [.. ReductionRow.Matches(Section("## 6.1 ", "### 6.2 ")).Cast<Match>()];
        rows.Length.ShouldBe(8, "§6.1 states eight 16-bit samples; the table parsed differently.");

        foreach (Match row in rows)
        {
            int sample = int.Parse(
                row.Groups["sample"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            (sample >> shift).ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                row.Groups["measured"].Value,
                "FS-07 §6 row 3's published rule does not reproduce the record's measurement for "
                    + $"0x{row.Groups["sample"].Value}.");
        }
    }

    [Fact]
    public void Every_row_9_4_lists_as_open_is_still_open_in_the_module_it_names()
    {
        foreach (Match claim in StaysOpenRow.Matches(Section("### 9.4 ", "## 10. ")).Cast<Match>())
        {
            string module = claim.Groups["module"].Value;
            int id = Number(claim, "id");

            IsClosed(OpenRow(module, id), id).ShouldBeFalse(
                $"§9.4 lists FS-{module} OPEN-{id} under the rows that STAY OPEN, but that module now "
                    + "records it as resolved. A sibling branch can strike a row hours after this "
                    + "record is written, so the inventory has to be re-read at every replay — left "
                    + "alone it sends the implementation children after a discovery task that no "
                    + "longer exists.");
        }
    }

    [Fact]
    public void Every_row_9_4_says_this_probe_opened_carries_its_provenance()
    {
        Match[] claims = [.. StaysOpenRow.Matches(Section("### 9.4 ", "## 10. ")).Cast<Match>()];
        claims.Length.ShouldBe(7, "§9.4 inventories seven rows; the table parsed differently.");

        foreach (Match claim in claims)
        {
            if (!claim.Groups["isNew"].Success)
            {
                continue;   // a row this probe inherited rather than opened owes it no provenance
            }

            string module = claim.Groups["module"].Value;
            int id = Number(claim, "id");
            string row = OpenRow(module, id);

            (row.Contains("RE-1241", StringComparison.Ordinal)
                || row.Contains("2026-09-13", StringComparison.Ordinal)).ShouldBeTrue(
                $"§9.4 says this probe OPENED FS-{module} OPEN-{id}, but that row names neither the "
                    + "tracker key nor the run date. Open ids collide across in-flight branches and "
                    + "get renumbered at every replay, so a row carrying no provenance is the one "
                    + "symptom of a renumber that landed on somebody else's row.");
        }
    }

    [Fact]
    public void Every_row_9_3_reports_as_struck_is_struck_in_FS_03()
    {
        Match[] claims = [.. StruckClaim.Matches(Section("### 9.3 ", "### 9.4 ")).Cast<Match>()];
        claims.Length.ShouldBeGreaterThan(
            0,
            "§9.3 now reports no row as struck. It is the table that tells a reader which questions "
                + "this run closed outright, and an empty one is either a lost edit or a claim "
                + "quietly dropped.");

        foreach (Match claim in claims)
        {
            int id = Number(claim, "id");

            IsClosed(OpenRow("03", id), id).ShouldBeTrue(
                $"§9.3 reports FS-03 OPEN-{id} as struck, but the row is neither struck nor marked "
                    + "resolved. A row this run only half-answered is still an open row: recording it "
                    + "as struck retires a discovery task that is still owed, and the FS row itself "
                    + "is the thing that says so.");
        }
    }

    /// <summary>An <c>OPEN-n</c> reference §9.3 sets in bold — the row a disposition is about.</summary>
    private static readonly Regex BoldOpenId = new(@"\*\*OPEN-(?<id>[0-9]+)\*\*", RegexOptions.None);

    /// <summary>
    /// One row of §9.3 reporting a question CLOSED rather than measured. <c>Resolved</c> is the
    /// Open-decisions tables' own word for a row that has stopped being a question, and §9.3's
    /// other dispositions — <c>struck</c>, <c>arm (i) measured</c> — are deliberately not this
    /// pattern: a half-answered row is still open and is asserted as such by §9.4's test.
    /// </summary>
    private static readonly Regex ResolvedRow = new(
        @"^\| FS-(?<module>[0-9]{2})[^\n]*`Resolved`[^\n]*$",
        RegexOptions.Multiline);

    [Fact]
    public void Every_row_9_3_reports_as_resolved_is_closed_in_the_module_it_names()
    {
        (string Module, int Id)[] claims = ResolvedClaims();
        claims.Length.ShouldBeGreaterThan(
            0,
            "§9.3 now reports no row as `Resolved`. Striking a row outright and resolving one are "
                + "different dispositions and this table carries both; the struck half is asserted "
                + "above, and an empty resolved half is either a lost edit or a claim quietly "
                + "dropped.");

        foreach ((string module, int id) in claims)
        {
            IsClosed(OpenRow(module, id), id).ShouldBeTrue(
                $"§9.3 reports FS-{module} OPEN-{id} as `Resolved`, but that module still carries the "
                    + "row as an open question. It is §9.4's hazard from the other side: a disposition "
                    + "is a claim about ANOTHER document, and the modules move underneath this record "
                    + "between one replay and the next. This row is the one where that matters most — "
                    + "it is a row opened on a different front and closed here on this run's own "
                    + "measurement, so nothing but this re-read says it stayed closed.");
        }
    }

    /// <summary>
    /// Runs of whitespace, and the <c>///</c> a wrapped XML-doc remark carries across each break.
    /// </summary>
    private static readonly Regex LineBreak = new(@"(?:\s|///)+", RegexOptions.None);

    /// <summary>
    /// How far apart the two reduction rules are, wherever a document states it — <c>16 256 of the
    /// 65 536</c>. Four sites carry the number and two of them wrap a line inside the sentence, so
    /// it is matched against unwrapped text.
    /// </summary>
    private static readonly Regex DisagreementCount = new(
        @"(?<count>[0-9]{1,3}(?: [0-9]{3})*) of the 65 536",
        RegexOptions.None);

    /// <summary>
    /// The criterion FS-07 §6 and <c>PngDecoder.Decode</c>'s remarks state in prose for WHICH
    /// samples the two rules disagree.
    /// </summary>
    private static readonly Regex DisagreementBoundInProse = new(
        @"differs from their high byte by (?<threshold>[0-9]+) or more, in either direction",
        RegexOptions.None);

    /// <summary>
    /// The same criterion as §6.1 of the record states it: an expression rather than a sentence.
    /// The subtraction is matched as <c>\S</c> because the record writes a typographic minus where
    /// a reader would type a hyphen, and which one it is is not the claim.
    /// </summary>
    private static readonly Regex DisagreementBoundInRecord = new(
        @"abs\(\(v & 0xFF\) \S \(v >> 8\)\) >= (?<threshold>[0-9]+)",
        RegexOptions.None);

    /// <summary>
    /// §6.1's two worked examples of the bound running in both directions —
    /// <c>(`0x00FF` → `01` against `00`)</c>, the rounded value first and the truncated one second.
    /// </summary>
    private static readonly Regex DirectionExample = new(
        @"\(`0x(?<sample>[0-9A-F]{4})` \S `(?<rounded>[0-9a-f]{2})` against `(?<truncated>[0-9a-f]{2})`\)",
        RegexOptions.None);

    /// <summary>
    /// The count and the criterion behind FS-07 §6 row 3, re-derived rather than read.
    /// </summary>
    /// <remarks>
    /// Unlike every other assertion in this class, this one needs no oracle: both candidate rules
    /// are pure functions of a 16-bit sample, so how far apart they are is a fact about arithmetic —
    /// and it is restated in four places (three sentences of FS-07 and one <c>src/</c> remark), none
    /// of which is derivable from the others once written down. The number is what makes row 3 a
    /// rule worth measuring rather than an implementation detail, and the criterion beside it is
    /// what says §6.1's eight samples were the right eight to author.
    /// </remarks>
    [Fact]
    public void The_two_reduction_rules_disagree_on_the_count_FS_07_and_the_decoder_publish()
    {
        int disagreements = 0;
        for (int sample = 0; sample <= 0xFFFF; sample++)
        {
            if (Truncated(sample) != Rounded(sample))
            {
                disagreements++;
            }
        }

        string section = LineBreak.Replace(Section("### 6.1 ", "### 6.2 "), " ");
        Match bound = DisagreementBoundInRecord.Match(section);
        bound.Success.ShouldBeTrue(
            "§6.1 no longer states the bound its eight samples were chosen against, so nothing in "
                + "the record says why those eight and not another eight — and the sentence that "
                + "says the bound runs in both directions has nothing left to be about.");

        int threshold = Number(bound, "threshold");
        int counterexample = -1;
        for (int sample = 0; sample <= 0xFFFF && counterexample < 0; sample++)
        {
            bool disagrees = Truncated(sample) != Rounded(sample);
            bool insideBound = Math.Abs((sample & 0xFF) - Truncated(sample)) >= threshold;

            if (disagrees != insideBound)
            {
                counterexample = sample;
            }
        }

        counterexample.ShouldBeLessThan(
            0,
            $"§6.1's bound — a byte distance of {threshold} or more — and the two rules part company "
                + $"at 0x{counterexample:X4}. The bound is what the probe authored its raster from, so "
                + "a bound that admits the wrong samples is a raster that measures the wrong thing, "
                + "and §6.1's whole claim to have separated the rules goes with it.");

        Match[] examples = [.. DirectionExample.Matches(section).Cast<Match>()];
        examples.Length.ShouldBe(
            2,
            "§6.1 works the bound in both directions with one example each — a low byte far enough "
                + "ABOVE the high one to round up, and one far enough below to round down. Its eight "
                + "samples only exercise the upward half, so the downward example is the only thing "
                + "in the record standing for the other side of the bound.");

        foreach (Match example in examples)
        {
            int sample = int.Parse(
                example.Groups["sample"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            Rounded(sample).ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                example.Groups["rounded"].Value,
                $"§6.1's worked example for 0x{sample:X4} states a rounded value the rounding rule "
                    + "does not give.");
            Truncated(sample).ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                example.Groups["truncated"].Value,
                $"§6.1's worked example for 0x{sample:X4} states a truncated value the high byte "
                    + "is not.");
        }

        string[] sites = [Fs07, Decoder];
        foreach (string site in sites)
        {
            string text = Unwrapped(site);

            Match[] counts = [.. DisagreementCount.Matches(text).Cast<Match>()];
            counts.Length.ShouldBeGreaterThan(
                0,
                $"{site} no longer says how many of the 65 536 samples the two reduction rules "
                    + "disagree on. Without it row 3 reads as an implementation detail, and the "
                    + "reason the rig was asked at all — that the two rules are far enough apart to "
                    + "see on a page — is gone from the document that states the rule.");

            foreach (Match count in counts)
            {
                int.Parse(
                    count.Groups["count"].Value.Replace(" ", string.Empty, StringComparison.Ordinal),
                    CultureInfo.InvariantCulture)
                    .ShouldBe(
                        disagreements,
                        $"{site} says the two rules disagree on {count.Groups["count"].Value} of the "
                            + $"65 536 samples; they disagree on {disagreements}. The number is "
                            + "hand-derived prose in four places and no two of them are edited "
                            + "together.");
            }

            Match prose = DisagreementBoundInProse.Match(text);
            prose.Success.ShouldBeTrue(
                $"{site} states how MANY samples the two rules disagree on and no longer states "
                    + "WHICH. Half of that claim is unfalsifiable on its own: the count says a rule "
                    + "was needed, the criterion says which raster can measure one.");

            Number(prose, "threshold").ShouldBe(
                threshold,
                $"{site}'s byte distance is not the one §6.1 authored its raster against, so one of "
                    + "the two is wrong about which samples separate the rules.");
        }
    }

    /// <summary>§6.1's sentence naming the three samples FS-07's row offered as its task.</summary>
    private static readonly Regex OfferedSamples = new(
        @"That row suggested `0x(?<first>[0-9A-F]{4})`, `0x(?<second>[0-9A-F]{4})` and `0x(?<third>[0-9A-F]{4})`",
        RegexOptions.None);

    /// <summary>The distances §6.1 states between those three samples' two bytes.</summary>
    private static readonly Regex OfferedDistances = new(
        @"low and high bytes differ by (?<first>[0-9]+), (?<second>[0-9]+) and (?<third>[0-9]+)",
        RegexOptions.None);

    /// <summary>The distances §6.1 states for the three it authored instead.</summary>
    private static readonly Regex UsedDistances = new(
        @"The three used differ by (?<first>[0-9]+), (?<second>[0-9]+) and (?<third>[0-9]+)",
        RegexOptions.None);

    /// <summary>
    /// The row's own arithmetic for each sample its task offered:
    /// <c>`0xFF7F` is `0xff` under both</c>.
    /// </summary>
    private static readonly Regex UnderBothRules = new(
        @"`0x(?<sample>[0-9A-F]{4})` is `0x(?<value>[0-9a-f]{2})` under both",
        RegexOptions.None);

    /// <summary>
    /// The record's reason for not authoring the raster its FS row asked for.
    /// </summary>
    /// <remarks>
    /// A discovery task is a promise about what a probe will do, and this probe did something else:
    /// the row named three samples, and the record says none of them could have separated the two
    /// rules. That is the only kind of departure a reader cannot check by reading — it is arithmetic
    /// on six hex constants spread across two documents — and it is load-bearing twice over, because
    /// the row is now `Resolved` on the substituted raster and the sentence explaining the swap is
    /// what stands between that and an unexplained deviation from a published task.
    /// </remarks>
    [Fact]
    public void The_samples_the_reduction_rows_task_offered_could_not_have_separated_the_rules()
    {
        string section = LineBreak.Replace(Section("### 6.1 ", "### 6.2 "), " ");

        Match offered = OfferedSamples.Match(section);
        offered.Success.ShouldBeTrue(
            "§6.1 no longer names the three samples the reduction row's discovery task offered. That "
                + "sentence answers the obvious question about this measurement — why the probe did "
                + "not simply author what the row asked for — and the answer is arithmetic, so "
                + "dropping it leaves an unexplained departure from a published task.");

        Match offeredDistances = OfferedDistances.Match(section);
        offeredDistances.Success.ShouldBeTrue(
            "§6.1 no longer states how far apart the offered samples' bytes are, which is the whole "
                + "of its reason for rejecting them.");

        string[] positions = ["first", "second", "third"];
        foreach (string position in positions)
        {
            int sample = int.Parse(
                offered.Groups[position].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            Math.Abs((sample & 0xFF) - Truncated(sample)).ShouldBe(
                Number(offeredDistances, position),
                $"§6.1's stated byte distance for 0x{sample:X4} is not the distance between its two "
                    + "bytes, so the sentence rejecting it rejects it on a number that is not true "
                    + "of it.");

            Truncated(sample).ShouldBe(
                Rounded(sample),
                $"§6.1 says a raster built from the offered samples 'would have measured nothing', "
                    + $"but 0x{sample:X4} DOES separate the two rules — so the row's task was "
                    + "answerable as written and this record's reason for departing from it is "
                    + "false.");
        }

        Match usedDistances = UsedDistances.Match(section);
        usedDistances.Success.ShouldBeTrue(
            "§6.1 no longer states the byte distances of the three samples it used instead, so the "
                + "comparison it draws against the offered three has only one side.");

        int[] discriminators =
        [
            .. ReductionRow.Matches(Section("### 6.1 ", "### 6.2 "))
                .Cast<Match>()
                .Select(static row => int.Parse(
                    row.Groups["sample"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                .Where(static sample => Truncated(sample) != Rounded(sample)),
        ];

        discriminators.Length.ShouldBe(
            positions.Length,
            "§6.1 compares 'the three used' against the three offered, and its table no longer holds "
                + "three samples that separate the rules.");

        for (int i = 0; i < positions.Length; i++)
        {
            Math.Abs((discriminators[i] & 0xFF) - Truncated(discriminators[i])).ShouldBe(
                Number(usedDistances, positions[i]),
                $"§6.1's 'the three used differ by' does not describe 0x{discriminators[i]:X4}, which "
                    + "is the sample in that position of its own table.");
        }

        int[] resolved = [.. ResolvedClaims().Where(static claim => claim.Module == "07").Select(static claim => claim.Id)];
        resolved.Length.ShouldBe(
            1,
            "§9.3 reports exactly one FS-07 row resolved on this run's measurement — the reduction "
                + "row §6.1 answers. The sentences below are claims about that row and have nowhere "
                + "to point without it.");

        string row = OpenRow("07", resolved[0]);
        string phrase = $"`0x{offered.Groups["first"].Value}`, `0x{offered.Groups["second"].Value}` "
            + $"and `0x{offered.Groups["third"].Value}`";

        row.ShouldContain(
            phrase,
            customMessage: $"FS-07 OPEN-{resolved[0]}'s own account of the task it set no longer "
                + "offers the three samples §6.1 says it offered. The record's reason for authoring "
                + "different ones is a claim about that row, and a row that moved leaves the reason "
                + "behind it describing nothing.");

        Match[] both = [.. UnderBothRules.Matches(row).Cast<Match>()];
        both.Length.ShouldBe(
            positions.Length,
            $"FS-07 OPEN-{resolved[0]} publishes what each offered sample comes back as under both "
                + "rules, and three is how many it offered. That arithmetic is the row's own reason "
                + "for closing on a raster it did not ask for.");

        foreach (Match claim in both)
        {
            int sample = int.Parse(
                claim.Groups["sample"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            Truncated(sample).ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                claim.Groups["value"].Value,
                $"FS-07 OPEN-{resolved[0]} says 0x{sample:X4} is that value under both rules; "
                    + "truncation gives another.");
            Rounded(sample).ToString("x2", CultureInfo.InvariantCulture).ShouldBe(
                claim.Groups["value"].Value,
                $"FS-07 OPEN-{resolved[0]} says 0x{sample:X4} is that value under both rules; "
                    + "rounding gives another.");
        }
    }

    /// <summary>The Open-decisions row of an FS module, by id — struck or not.</summary>
    /// <param name="module">The module's two-digit number, as §9's tables spell it.</param>
    /// <param name="id">The row's <c>OPEN-n</c> number.</param>
    /// <returns>The row's whole line.</returns>
    private static string OpenRow(string module, int id)
    {
        string[] lines = RepoPaths.Lines(ModulePath(module));
        int index = Array.FindIndex(
            lines,
            line => line.StartsWith($"| OPEN-{id} ", StringComparison.Ordinal)
                || line.StartsWith($"| ~~OPEN-{id}~~", StringComparison.Ordinal));

        index.ShouldBeGreaterThanOrEqualTo(
            0,
            $"FS-{module} has no Open-decisions row for OPEN-{id}, which §9 of the probe record names. "
                + "Either the id is a renumber that was not carried through, or the row was removed "
                + "rather than struck.");

        return lines[index];
    }

    /// <summary>
    /// Whether a row has stopped being an open question. Both spellings are in use and neither is
    /// the house style: RE-1163 struck the <em>id</em> of FS-03 OPEN-51, while this run struck the
    /// question <em>text</em> of OPEN-50 and left its id plain.
    /// </summary>
    /// <param name="row">The row's whole line.</param>
    /// <param name="id">The row's <c>OPEN-n</c> number.</param>
    /// <returns><see langword="true"/> when the row is struck or marked resolved.</returns>
    private static bool IsClosed(string row, int id) =>
        row.StartsWith($"| ~~OPEN-{id}~~", StringComparison.Ordinal)
        || row.Contains("**RESOLVED**", StringComparison.Ordinal)
        || row.Contains("**Resolved ", StringComparison.Ordinal);

    /// <summary>The file that carries an FS module's Open-decisions table.</summary>
    /// <param name="module">The module's two-digit number.</param>
    /// <returns>The repo-relative path.</returns>
    private static string ModulePath(string module) => module switch
    {
        "01" => Fs01,
        "03" => Fs03,
        "07" => Fs07,
        _ => throw new InvalidOperationException(
            $"§9 of the probe record names FS-{module}, which this class has no path for. Add it "
                + "beside the other three."),
    };

    /// <summary>One named capture as an integer.</summary>
    /// <param name="match">The match to read.</param>
    /// <param name="group">The capture's name.</param>
    /// <returns>The captured number.</returns>
    private static int Number(Match match, string group) =>
        int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    /// <summary>
    /// The reduction FS-07 §6 row 3 publishes: the high byte, low byte discarded.
    /// </summary>
    /// <param name="sample">A 16-bit sample.</param>
    /// <returns>The 8-bit value.</returns>
    private static int Truncated(int sample) => sample >> 8;

    /// <summary>
    /// The candidate that row names and rejects — PNG 1.2 §13.12's rescaling, <c>round(v / 257)</c>.
    /// No sample is ever a midpoint (<c>257k + 128.5</c> is not an integer), so the rounding mode
    /// decides nothing; it is stated because leaving it to the default would be the one choice here
    /// that is not written down anywhere.
    /// </summary>
    /// <param name="sample">A 16-bit sample.</param>
    /// <returns>The 8-bit value.</returns>
    private static int Rounded(int sample) =>
        (int)Math.Round(sample / 257.0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A file's text as sentences rather than as lines: every run of whitespace, and the <c>///</c>
    /// a wrapped XML-doc remark carries across each break, collapsed to one space. A claim restated
    /// in four documents is wrapped differently in each — two of the four wrap inside the number —
    /// so matching per line would quietly hold only the copies that happen to fit on one.
    /// </summary>
    /// <param name="relative">The repo-relative file.</param>
    /// <returns>The file's text with its line breaks collapsed.</returns>
    private static string Unwrapped(string relative) =>
        LineBreak.Replace(RepoPaths.Text(relative), " ");

    /// <summary>
    /// Every module-and-id pair §9.3 reports as <c>Resolved</c>. Read off the table rather than
    /// named here: open ids collide across branches and are renumbered at every replay, so an id
    /// this class declared would be a copy to renumber rather than a claim to check.
    /// </summary>
    /// <returns>The module's two-digit number and the row's id, one pair per bolded row.</returns>
    private static (string Module, int Id)[] ResolvedClaims()
    {
        List<(string Module, int Id)> claims = [];

        foreach (Match row in ResolvedRow.Matches(Section("### 9.3 ", "### 9.4 ")).Cast<Match>())
        {
            string module = row.Groups["module"].Value;
            claims.AddRange(BoldOpenId
                .Matches(row.Value)
                .Cast<Match>()
                .Select(reference => (module, Number(reference, "id"))));
        }

        return [.. claims];
    }

    private static int[] ParseRow(string section, string prefix)
    {
        string line = section
            .Split('\n')
            .Single(candidate => candidate.StartsWith(prefix, StringComparison.Ordinal));

        return [.. line
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Skip(1)
            .Select(static cell => int.Parse(cell, CultureInfo.InvariantCulture))];
    }

    private static string Section(string from, string to)
    {
        string text = RepoPaths.Text(Record);
        int start = text.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        return end < 0 ? text[start..] : text[start..end];
    }
}
