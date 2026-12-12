using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The committed asset <c>spec/drawing/preset-geometries.json</c> against FS-19 §2.1/§2.2 — which
/// presets it carries, the provenance it claims, and the digest that makes an edit to a derived
/// table a red test rather than a silent divergence from the standard it transcribes.
/// </summary>
public sealed class PresetGeometryAssetTests
{
    private const string Fs19 = "docs/FS/FS-19-drawing-shapes.md";

    /// <summary>
    /// The SHA-256 of the committed asset's bytes, lowercase hex.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is the pin the WI asks for, and it pins the transcription rather than the source.</b>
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
        "9660f1890c54d04816989f4ab1aff179b5b57c6c3b6d8dae80effc1c0aaacd5e";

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
    public void The_asset_carries_every_tier_1_candidate_that_has_a_definition_and_nothing_else()
    {
        IEnumerable<string> expected = Fs19Tier1.Transcribed;
        ImmutableArray<string> carried = [.. Asset.Presets.Select(static p => p.Name)];

        // As sets, because the asset is ordered by the attachment's own declaration order and
        // FS-19 §2.2's list is ordered by shape family — two different orders of one membership.
        carried.Order(StringComparer.Ordinal).ShouldBe(
            expected.Order(StringComparer.Ordinal),
            Case.Sensitive,
            "the asset's membership is FS-19 §2.2's candidate list minus the candidates the "
            + "standard's own attachment states no definition for");
    }

    [Fact]
    public void Every_candidate_the_standard_states_no_definition_for_is_absent_and_named()
    {
        foreach (string missing in Fs19Tier1.WithoutADefinition)
        {
            Fs19Tier1.Candidates.ShouldContain(
                missing,
                $"'{missing}' is only interesting because FS-19 §2.2 lists it");

            PresetGeometryTable.TryGet(missing, out PresetGeometryDefinition? definition)
                .ShouldBeFalse(
                    $"nothing may be invented for '{missing}': ECMA-376 Part 1's attachment has no "
                    + "presetShapeDefinition for it, so FS-19 §2.1's F-LAY-shape-geometry-other arm "
                    + "is what the painter owes it");
            definition.ShouldBeNull();
        }

        // And the asset says so about itself, so a reader of the file learns it without the FS.
        Asset.Provenance.ShouldContainKey("sourceSha256");
        RepoPaths.Text(PresetGeometryTable.SourcePath)
            .ShouldContain("\"candidatesWithNoDefinition\"");
    }

    [Fact]
    public void FS_19_2_2_lists_exactly_the_candidates_this_suite_transcribes()
    {
        // The FS is the requirement, so the list above has to be the FS's list and not a copy that
        // drifted. Read from the document's own code block: the names are whitespace-separated
        // words between §2.2's fence markers.
        string document = RepoPaths.Text(Fs19);
        int heading = document.IndexOf("### 2.2 The tier-1 candidate set", StringComparison.Ordinal);
        heading.ShouldBeGreaterThan(0, $"{Fs19} §2.2 is where the candidate list lives");

        int open = document.IndexOf("```", heading, StringComparison.Ordinal);
        int close = document.IndexOf("```", open + 3, StringComparison.Ordinal);
        open.ShouldBeGreaterThan(0);
        close.ShouldBeGreaterThan(open);

        string[] listed = document[(open + 3)..close]
            .Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);

        listed.ShouldBe(
            Fs19Tier1.Candidates,
            Case.Sensitive,
            "FS-19 §2.2's list and Fs19Tier1.Candidates are two transcriptions of one set; when the "
            + "FS moves, this class moves with it in the same commit");
    }

    [Fact]
    public void No_transcribed_path_uses_a_shading_fill_mode_which_is_OPEN_6_answered()
    {
        // FS-19 §2.1's fill-mode rule: the four shading modes ask for a factor the standard does
        // not give, so a preset that uses one is tier 2. Reading the attachment at this phase found
        // 27 presets in that position and NONE of them in §2.2's candidate list — so OPEN-6's
        // answer is "the rule excludes nothing", and the ≥ 95 % coverage claim needs no re-taking
        // on its account. This is that reading, held.
        foreach (PresetGeometryDefinition definition in Asset.Presets)
        {
            foreach (GeometryPath path in definition.Paths)
            {
                path.Fill.ShouldBeOneOf(
                    GeometryPathFill.Norm,
                    GeometryPathFill.None);
            }
        }
    }

    [Fact]
    public void Every_preset_the_census_observed_is_in_the_table_so_coverage_is_still_one_hundred_percent()
    {
        int total = Fs19Tier1.Observed.Sum(static row => row.Occurrences);

        (string Preset, int Occurrences)[] absent =
        [
            .. Fs19Tier1.Observed.Where(static row =>
                !PresetGeometryTable.TryGet(row.Preset, out PresetGeometryDefinition? _)),
        ];

        // One assertion, in the units OPEN-6 states its claim in: a preset the table drops subtracts
        // its own occurrences from the covered total, and the message names what went missing. The
        // count is built from the misses rather than accumulated over the loop, so it can differ
        // from `total` — the earlier form added every row unconditionally and could not.
        int covered = total - absent.Sum(static row => row.Occurrences);

        covered.ShouldBe(
            total,
            "FS-19 §2.1's OPEN-6 forbids excluding any of the twelve presets the census observed "
            + "without re-taking the ≥ 95 % coverage claim. Absent from the table: "
            + (absent.Length == 0
                ? "none"
                : string.Join(
                    ", ",
                    absent.Select(static row => FormattableString.Invariant(
                        $"{row.Preset} ({row.Occurrences} occurrences)")))));

        total.ShouldBe(1187, "the unpublished corpus-intake record shape-census's own total");
    }

    [Fact]
    public void Seven_presets_state_commands_after_a_close_and_fourteen_hold_a_path_of_several_runs()
    {
        // FS-19 §2.3 rule 9's two cardinals, measured over the committed asset rather than asserted
        // about it. Rule 9 rests on both: `close` ends a subpath and not the path, which only
        // matters because commands follow one in seven definitions; and a ShapeSubpath is per
        // a:path and not per M, which only matters because fourteen definitions put more than one
        // M-delimited run inside one path. `ShapeOutline`'s remarks state the same two numbers.
        string[] afterClose =
        [
            .. Asset.Presets
                .Where(static definition => definition.Paths.Any(static path => path.Commands
                    .Take(path.Commands.Length - 1)
                    .Any(static command => command.Command == GeometryCommand.Close)))
                .Select(static definition => definition.Name)
                .Order(StringComparer.Ordinal),
        ];

        afterClose.ShouldBe(
            (string[])
            [
                "donut", "flowChartMultidocument", "frame", "mathDivide", "mathEqual", "noSmoking",
                "stripedRightArrow",
            ],
            "FS-19 §2.3 rule 9 and ShapeOutline's remarks name exactly these seven. cloudCallout is "
            + "not one of them — every close it states is the last command of its own path — and it "
            + "separates the two fill rules through its fifth path, which states none (OPEN-29)");

        foreach (PresetGeometryDefinition definition in Asset.Presets)
        {
            foreach (GeometryPath path in definition.Paths)
            {
                for (int i = 0; i < path.Commands.Length - 1; i++)
                {
                    if (path.Commands[i].Command == GeometryCommand.Close)
                    {
                        // The other half of rule 9: what follows a close is always a moveTo, which
                        // §20.1.9.6's "any further lines or curves that follow" does not cover.
                        path.Commands[i + 1].Command.ShouldBe(
                            GeometryCommand.MoveTo,
                            $"{definition.Name} states a {path.Commands[i + 1].Command} after a close");
                    }
                }
            }
        }

        Asset.Presets
            .Count(static definition => definition.Paths.Any(static path =>
                path.Commands.Count(static command => command.Command == GeometryCommand.MoveTo) > 1))
            .ShouldBe(
                14,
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
        Asset.Provenance["census"].ShouldBe("unpublished corpus-intake record: shape census");
        Asset.Provenance["adr"].ShouldBe("docs/adr/021-preset-geometry-transcription.md");

        // The derivation sentence is what makes the file checkable against its source at all, so
        // its absence is a refusal at the parse; that it says what it must is asserted here.
        Asset.Provenance["derivation"].ShouldContain("attribute for attribute");

        // ADR-021 exists and cites the same digest, so the two records cannot drift apart silently.
        RepoPaths.Text(Asset.Provenance["adr"]).ShouldContain(SourceDigest);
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

            // Every guide's formula names one of the seventeen operators and carries its arity,
            // which is the one property of the transcription the evaluator cannot recover from.
            foreach (GeometryGuide guide in definition.AdjustValues.Concat(definition.Guides))
            {
                string[] parts = guide.Formula.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries);
                int arity = GeometryGuideEvaluator.Arity(parts[0]);
                arity.ShouldBeGreaterThan(
                    -1,
                    $"'{definition.Name}' guide '{guide.Name}' uses the operator '{parts[0]}'");
                (parts.Length - 1).ShouldBe(
                    arity,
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
    public void Exactly_the_two_presets_that_state_no_text_rectangle_have_none()
    {
        // OPEN-22's absent arm, now reachable and named. §20.1.9.22 states the default outright —
        // "The default for this rectangle is the bounding box for the shape" — so the arm is a
        // quotation rather than a fallback, and which presets take it is a fact about the
        // attachment.
        ImmutableArray<string> without =
            [.. Asset.Presets.Where(static p => p.TextRect is null).Select(static p => p.Name)];

        without.Order(StringComparer.Ordinal).ShouldBe(
            (string[])["line", "lineInv"],
            Case.Sensitive,
            "two tier-1 presets state no a:rect; §7.1's first arm covers them, and the census "
            + "counted 71 occurrences of `line`, so the arm is exercised by real files");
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
