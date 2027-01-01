using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The committed asset <c>spec/drawing/preset-geometries.json</c> against FS-19 §2.1/§2.2 — which
/// presets it carries, the provenance it claims, and the digest that makes an edit to a derived
/// table a red test rather than a silent divergence from the standard it transcribes.
/// </summary>
public sealed class PresetGeometryAssetTests
{
    /// <summary>
    /// The SHA-256 of the committed asset's bytes, lowercase hex.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This pins the transcription rather than the source.</b>
    /// The file is a derived table (ADR-017's sense, argued in ADR-021): its content is a mechanical
    /// projection of <c>presetShapeDefinitions.xml</c>, so any edit to it is either a re-transcription
    /// — which moves this constant in the same commit, with the source digest in the file's own
    /// provenance block moving too — or a hand edit, which is the thing a derived table must not
    /// have. There is no third case, which is why a whole-file digest is the right instrument here
    /// and would be the wrong one for hand-authored geometry.
    /// </para>
    /// <para>
    /// <b>Taken over the bytes as committed</b>, including the trailing newline the format gate
    /// requires: the artefact is the file, not a normalisation of it.
    /// </para>
    /// </remarks>
    private const string AssetDigest =
        "0e9e709697b58e1d5ea122e846cd7288e32f7db9edc9914a521b03a86b06bbec";

    /// <summary>
    /// The SHA-256 of the <c>presetShapeDefinitions.xml</c> the asset was transcribed from —
    /// ECMA-376 Part 1, 5th edition, Annex H's electronic attachment.
    /// </summary>
    private const string SourceDigest =
        "2f7c868d857c1e3c4b5a6068759fe0e07d77ad58377a6618d1b02ba3507b6939";

    private static PresetGeometryAsset Asset => PresetGeometryTable.Asset;

    [Fact]
    public void The_committed_asset_still_hashes_to_the_transcription_this_class_pins()
    {
        byte[] committed = File.ReadAllBytes(RepoPaths.File(PresetGeometryTable.SourcePath));

        Convert.ToHexStringLower(SHA256.HashData(committed)).ShouldBe(
            AssetDigest,
            $"'{PresetGeometryTable.SourcePath}' is a mechanical transcription of ECMA-376 Part 1's "
            + "presetShapeDefinitions.xml (ADR-021). If this moved, either the transcription was "
            + "re-taken — in which case move this constant and the provenance block's sourceSha256 "
            + "in the same commit — or the derived table was edited by hand, which ADR-021 forbids.");
    }

    [Fact]
    public void The_embedded_resource_is_the_committed_file_byte_for_byte()
    {
        // The engine renders from the resource and the repository reviews the file, so the two
        // being one artefact is the whole reason FS-19 §2.1 names a path under spec/ rather than a
        // copy under src/. A build that embedded a stale copy would pass every other test here.
        byte[] embedded = PresetGeometryTable.ReadResource();
        byte[] committed = File.ReadAllBytes(RepoPaths.File(PresetGeometryTable.SourcePath));

        embedded.ShouldBe(committed);
    }

    [Fact]
    public void The_asset_carries_every_preset_but_the_one_its_source_leaves_out()
    {
        // As sets: the asset is in the attachment's own order, and FS-19 §2.2's list in that of the alphabet.
        Asset.Presets.Select(static p => p.Name).Append(Fs19Presets.Measured).Order(StringComparer.Ordinal).ShouldBe(
            Fs19Presets.Names.Order(StringComparer.Ordinal),
            Case.Sensitive);

        // The asset says so about itself, so a reader of the file learns it without the FS.
        RepoPaths.Text(PresetGeometryTable.SourcePath).ShouldContain("\"namesWithNoDefinition\"");
    }

    /// <summary>
    /// The up arrow is the down arrow standing on its head, whatever its adjusts and its box: what Excel prints
    /// (<c>LAY/shape-outlines</c>), and FS-19 §2.2's reason for a definition of ours.
    /// </summary>
    [Theory]
    [InlineData(66.0, 50.0, 50000.0, 50000.0)]
    [InlineData(36.0, 40.0, 30000.0, 30000.0)]
    [InlineData(48.0, 28.0, 70000.0, 70000.0)]
    [InlineData(48.0, 28.0, -5.0, 900000.0)]
    public void The_up_arrow_is_the_down_arrow_upside_down(double width, double height, double first, double second)
    {
        Dictionary<string, double> adjusts = new() { ["adj1"] = first, ["adj2"] = second };
        ShapeOutline.TryBuildPreset("upArrow", width, height, adjusts, out ImmutableArray<ShapeSubpath> up, out _).ShouldBeTrue();
        ShapeOutline.TryBuildPreset("downArrow", width, height, adjusts, out ImmutableArray<ShapeSubpath> down, out _).ShouldBeTrue();

        Corners(up, static y => y).ShouldBe(Corners(down, y => height - y), ignoreOrder: true);

        ShapeOutline.TryTextRect(Definition("upArrow"), width, height, adjusts, out IrRect above, out _).ShouldBeTrue();
        ShapeOutline.TryTextRect(Definition("downArrow"), width, height, adjusts, out IrRect below, out _).ShouldBeTrue();
        above.X.ShouldBe(below.X, 1e-9);
        above.W.ShouldBe(below.W, 1e-9);
        above.Y.ShouldBe(height - below.Y - below.H, 1e-9);
        above.H.ShouldBe(below.H, 1e-9);

        static IEnumerable<(double X, double Y)> Corners(ImmutableArray<ShapeSubpath> outline, Func<double, double> down) =>
            outline.ShouldHaveSingleItem().Segments.Where(static segment => segment.Args.Length == 2)
                .Select(segment => (Math.Round(segment.Args[0], 6), Math.Round(down(segment.Args[1]), 6)));

        static PresetGeometryDefinition Definition(string name) =>
            PresetGeometryTable.TryGet(name, out PresetGeometryDefinition? found) ? found : throw new InvalidOperationException(name);
    }

    /// <summary>The presets some of whose faces are lighter or darker than the shape (FS-19 §2.1).</summary>
    [Fact]
    public void Twenty_seven_presets_have_a_shaded_face() =>
        Asset.Presets
            .Count(static definition => definition.Paths.Any(static path => path.Fill is not (GeometryPathFill.Norm or GeometryPathFill.None)))
            .ShouldBe(27);

    [Fact]
    public void Every_preset_the_census_observed_is_in_the_table_so_coverage_is_still_one_hundred_percent()
    {
        int total = Fs19Presets.Observed.Sum(static row => row.Occurrences);

        (string Preset, int Occurrences)[] absent =
        [
            .. Fs19Presets.Observed.Where(static row =>
                !PresetGeometryTable.TryGet(row.Preset, out PresetGeometryDefinition? _)),
        ];

        // One assertion, in the units §2.2 states its claim in: a preset the table drops subtracts
        // its own occurrences from the covered total, and the message names what went missing. The
        // count is built from the misses rather than accumulated over the loop, so it can differ
        // from `total` — the earlier form added every row unconditionally and could not.
        int covered = total - absent.Sum(static row => row.Occurrences);

        covered.ShouldBe(
            total,
            "FS-19 §2.2 says that the table covers every preset the census observed. Absent from the table: "
            + (absent.Length == 0
                ? "none"
                : string.Join(
                    ", ",
                    absent.Select(static row => FormattableString.Invariant(
                        $"{row.Preset} ({row.Occurrences} occurrences)")))));

        total.ShouldBe(1187, "the unpublished corpus-intake record shape-census's own total");
    }

    [Fact]
    public void Commands_follow_a_close_in_thirty_five_presets_and_forty_one_hold_a_path_of_several_runs()
    {
        // FS-19 §2.3 rule 9's two cardinals, measured over the committed asset rather than asserted
        // about it. Rule 9 rests on both: `close` ends a subpath and not the path, which only
        // matters because commands follow one; and a ShapeSubpath is per a:path and not per M, which
        // only matters because definitions put more than one M-delimited run inside one path.
        // `ShapeOutline`'s remarks state the same two numbers.
        string[] afterClose =
        [
            .. Asset.Presets
                .Where(static definition => definition.Paths.Any(static path => path.Commands
                    .Take(path.Commands.Length - 1)
                    .Any(static command => command.Command == GeometryCommand.Close)))
                .Select(static definition => definition.Name)
                .Order(StringComparer.Ordinal),
        ];

        afterClose.Length.ShouldBe(35);
        List<string> lines = [];
        foreach (PresetGeometryDefinition definition in Asset.Presets)
        {
            foreach (GeometryPath path in definition.Paths)
            {
                for (int i = 0; i < path.Commands.Length - 1; i++)
                {
                    if (path.Commands[i].Command == GeometryCommand.Close
                        && path.Commands[i + 1].Command != GeometryCommand.MoveTo)
                    {
                        path.Commands[i + 1].Command.ShouldBe(GeometryCommand.LnTo, definition.Name);
                        lines.Add(definition.Name);
                    }
                }
            }
        }

        // What follows a close is a moveTo, which §20.1.9.6's "any further lines or curves that follow" does not
        // cover, but for the bar beside the text of these.
        lines.ShouldBe(
            (string[])
            [
                "accentBorderCallout1", "accentBorderCallout2", "accentBorderCallout3",
                "accentCallout1", "accentCallout2", "accentCallout3",
            ]);

        Asset.Presets
            .Count(static definition => definition.Paths.Any(static path =>
                path.Commands.Count(static command => command.Command == GeometryCommand.MoveTo) > 1))
            .ShouldBe(
                41,
                "the presets whose relative run winding is the geometry — the reason @fill and "
                + "@stroke are carried per a:path rather than per subpath");
    }

    [Fact]
    public void The_provenance_block_names_the_edition_the_source_and_its_digest()
    {
        Asset.Provenance["sourceFile"].ShouldBe("presetShapeDefinitions.xml");
        Asset.Provenance["sourceSha256"].ShouldBe(SourceDigest);
        Asset.Provenance["edition"].ShouldContain("5th edition");
        Asset.Provenance["edition"].ShouldContain("December 2016");
        Asset.Provenance["archiveUrl"].ShouldStartWith("https://ecma-international.org/");
        Asset.Provenance["adr"].ShouldBe("docs/adr/021-preset-geometry-transcription.md");

        // The derivation sentence is what makes the file checkable against its source at all, so
        // its absence is a refusal at the parse; that it says what it must is asserted here.
        Asset.Provenance["derivation"].ShouldContain("attribute for attribute");
    }

    [Fact]
    public void Every_definition_is_shaped_the_way_FS_19_2_1_fixes_it()
    {
        foreach (PresetGeometryDefinition definition in Asset.Presets)
        {
            definition.Paths.ShouldNotBeEmpty($"'{definition.Name}' has no path");

            foreach (GeometryPath path in definition.Paths)
            {
                path.Commands.ShouldNotBeEmpty();
                path.Commands[0].Command.ShouldBe(
                    GeometryCommand.MoveTo,
                    $"'{definition.Name}' has a path that does not begin with moveTo");
                path.Width.ShouldBeGreaterThanOrEqualTo(0);
                path.Height.ShouldBeGreaterThanOrEqualTo(0);

                foreach (GeometryPathCommand command in path.Commands)
                {
                    command.Args.Length.ShouldBe(GeometryPathCommand.Arity(command.Command));
                }
            }

            // Every guide's formula names one of the seventeen operators and carries its arity, which is the one
            // property of the transcription the evaluator cannot recover from — but for "+-" in the three circular
            // arrows, which state one value more than it takes (FS-19 §2.3).
            foreach (GeometryGuide guide in definition.AdjustValues.Concat(definition.Guides))
            {
                string[] parts = guide.Formula.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries);
                int arity = GeometryGuideEvaluator.Arity(parts[0]);
                arity.ShouldBeGreaterThan(
                    -1,
                    $"'{definition.Name}' guide '{guide.Name}' uses the operator '{parts[0]}'");
                int more = parts[0] == "+-" && definition.Name.EndsWith("ircularArrow", StringComparison.Ordinal) ? 1 : 0;
                (parts.Length - 1).ShouldBeInRange(
                    arity,
                    arity + more,
                    $"'{definition.Name}' guide '{guide.Name}': \"{guide.Formula}\"");
            }

            // Every avLst entry is a `val` formula: §20.1.9.5 — "An adjust value is simply a guide
            // that has a value based formula specified. That is, no calculation takes place."
            foreach (GeometryGuide adjust in definition.AdjustValues)
            {
                adjust.Formula.ShouldStartWith(
                    "val ",
                    Case.Sensitive,
                    $"'{definition.Name}' adjust '{adjust.Name}' is not a val formula");
            }
        }
    }

    [Fact]
    public void Exactly_the_five_presets_that_state_no_text_rectangle_have_none()
    {
        // FS-19 §7.1 says where their text stands; which presets they are is a fact about the attachment.
        ImmutableArray<string> without =
            [.. Asset.Presets.Where(static p => p.TextRect is null).Select(static p => p.Name)];

        without.Order(StringComparer.Ordinal).ShouldBe(
            (string[])["chartPlus", "chartStar", "chartX", "line", "lineInv"],
            Case.Sensitive);
    }

    [Fact]
    public void A_malformed_asset_is_refused_at_the_parse()
    {
        // The refusal has to be loud, because this asset ships inside the assembly that reads it:
        // a half-populated table would draw the wrong outline long after the build that broke it.
        Should.Throw<InvalidOperationException>(
                () => PresetGeometryAsset.Parse(Encoding.UTF8.GetBytes("{"), "probe"))
            .Message.ShouldContain("it is not well-formed JSON");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes("""{"assetVersion":1,"provenance":{},"presets":{}}"""),
                "probe"))
            .Message.ShouldContain("provenance.sourceFile is missing");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(presets: """{"rect":{"nope":1}}""")),
                "probe"))
            .Message.ShouldContain("unknown member 'nope'");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(
                    presets: """{"rect":{"pathLst":[{"cmds":[{"c":"lnTo","pts":["l","t"]}]}]}}""")),
                "probe"))
            .Message.ShouldContain("a path begins with moveTo");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(
                    presets: """{"rect":{"pathLst":[{"cmds":[{"c":"moveTo","pts":["l"]}]}]}}""")),
                "probe"))
            .Message.ShouldContain("it takes 2");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(
                    presets: """
                        {"rect":{"pathLst":[{"fill":"chartreuse","cmds":[
                          {"c":"moveTo","pts":["l","t"]},{"c":"lnTo","pts":["r","b"]}]}]}}
                        """)),
                "probe"))
            .Message.ShouldContain("not an ST_PathFillMode value");

        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(presets: "{}")),
                "probe"))
            .Message.ShouldContain("'presets' is empty");

        // Every message names the asset it came from, so an operator reading one knows which file
        // to look at rather than which reader threw.
        Should.Throw<InvalidOperationException>(
                () => PresetGeometryAsset.Parse(Encoding.UTF8.GetBytes("["), "probe"))
            .Message.ShouldContain("probe", Case.Sensitive);
    }

    [Fact]
    public void An_asset_version_this_reader_does_not_understand_is_refused()
    {
        Should.Throw<InvalidOperationException>(() => PresetGeometryAsset.Parse(
                Encoding.UTF8.GetBytes(Minimal(version: 2)),
                "probe"))
            .Message.ShouldContain("assetVersion is 2");
    }

    /// <summary>A smallest valid document, with one part swapped out per call.</summary>
    private static string Minimal(
        int version = 1,
        string presets = """{"rect":{"pathLst":[{"cmds":[{"c":"moveTo","pts":["l","t"]},{"c":"lnTo","pts":["r","b"]}]}]}}""")
        => string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {"assetVersion":{{version}},
             "provenance":{"sourceFile":"x","sourceSha256":"y","edition":"z","derivation":"d"},
             "presets":{{presets}}}
            """);
}
