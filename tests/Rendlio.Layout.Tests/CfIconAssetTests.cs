using System.Globalization;
using System.Text;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The committed asset <c>spec/icons/cf-icons.json</c> against FS-04 §5.10 — set membership and
/// order, id coverage, colour form, and the IR path grammar the geometry has to satisfy at emit
/// time.
/// </summary>
public sealed class CfIconAssetTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    private static CfIconAsset Asset => CfIcons.Asset;

    // ---- FS-04 §5.10's table -------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Fs0410Table.Sets), MemberType = typeof(Fs0410Table))]
    public void Every_set_FS_04_5_10_names_resolves_to_its_glyphs_lowest_to_highest(
        string setName,
        string[] expected)
    {
        Asset.TryGetSet(setName, out CfIconSet? set).ShouldBeTrue(
            $"FS-04 §5.10 tabulates '{setName}' and the asset has to carry it");

        set!.Icons.Count.ShouldBe(
            expected.Length,
            $"'{setName}' has {expected.Length} positions in FS-04 §5.10; n icons require n cfvos");

        set.Icons.Select(icon => icon.Id).ShouldBe(
            expected,
            $"'{setName}' positions are threshold order, lowest → highest — idx indexes this list");
    }

    [Fact]
    public void The_asset_tabulates_exactly_the_twenty_sets_FS_04_5_10_lists_in_its_order()
    {
        // Both directions, and the order too: a set the FS does not name would resolve to glyphs at
        // render time that no spec text authorises, and a missing one is FS-04 §5.10's W2508 raised
        // over a built-in set.
        Asset.Sets.Length.ShouldBe(Fs0410Table.SetCount);
        Asset.Sets.Select(set => set.Name).ShouldBe(Fs0410Table.Rows.Select(row => row.Set));
    }

    [Fact]
    public void The_transcribed_table_is_the_one_FS_04_5_10_actually_prints()
    {
        // Every set assertion in this class is held against Fs0410Table, which is a hand copy of
        // §5.10's table — so an edit to the FS (a set renamed, an id changed, a row added or taken
        // away) leaves all of them green while the asset quietly stops matching the text that IS the
        // requirement. This reads the table back out of the document and holds the copy to it. The
        // two rows §5.10 tabulates as "same shapes, gray" are expanded by the substitution its own
        // prose states, which is the one place the transcription is allowed to differ from the cells.
        string[] lines = RepoPaths.Lines(Fs04);

        int heading = Array.FindIndex(
            lines,
            static line => line.StartsWith("### 5.10 iconSet", StringComparison.Ordinal));
        heading.ShouldBeGreaterThanOrEqualTo(0, $"{Fs04} has no '### 5.10 iconSet' heading to read a table under");

        int separator = Array.FindIndex(lines, heading, static line => line.StartsWith("|---", StringComparison.Ordinal));
        separator.ShouldBeGreaterThan(heading, "§5.10's built-in-sets table is gone");

        List<(string Set, string[] Icons)> printed = [];
        for (int i = separator + 1; i < lines.Length && lines[i].StartsWith('|'); i++)
        {
            string[] cells = lines[i].Split('|');
            cells.Length.ShouldBe(4, $"{Fs04}:{i + 1} is not a two-column row of §5.10's table");

            string set = cells[1].Trim();
            if (set.EndsWith(" (x14)", StringComparison.Ordinal))
            {
                // The three x14 sets are marked as such in the Set column; the name Excel writes,
                // and the name the asset and `@iconSet` carry, is the part before the marker.
                set = set[..^" (x14)".Length];
            }

            printed.Add((set, Fs0410Ids(cells[2].Trim(), set, printed)));
        }

        printed.Count.ShouldBe(Fs0410Table.SetCount);
        printed.Select(static row => row.Set).ShouldBe(Fs0410Table.Rows.Select(static row => row.Set));

        for (int i = 0; i < printed.Count; i++)
        {
            printed[i].Icons.ShouldBe(
                Fs0410Table.Rows[i].Icons,
                $"Fs0410Table's '{printed[i].Set}' row is not the one FS-04 §5.10 prints");
        }
    }

    [Fact]
    public void The_twenty_sets_are_seventeen_classic_ones_and_three_x14_ones()
    {
        string[] x14 = ["3Triangles", "3Stars", "5Boxes"];

        Asset.Sets.Count(set => !x14.Contains(set.Name, StringComparer.Ordinal)).ShouldBe(17);
        foreach (string name in x14)
        {
            Asset.TryGetSet(name, out _).ShouldBeTrue($"'{name}' is one of FS-04 §5.10's three x14 sets");
        }
    }

    [Fact]
    public void The_gray_arrow_sets_are_the_coloured_ones_in_gray()
    {
        // FS-04 §5.10 tabulates 4ArrowsGray and 5ArrowsGray as "same shapes, gray" rather than
        // listing their ids. Fs0410Table derives them by the colour-suffix substitution 3ArrowsGray
        // spells out; this asserts the half of that phrase the derivation cannot express — that the
        // geometry really is the same path, not merely a plausibly-named second one.
        foreach ((string coloured, string gray) in new[]
                 {
                     ("3Arrows", "3ArrowsGray"),
                     ("4Arrows", "4ArrowsGray"),
                     ("5Arrows", "5ArrowsGray"),
                 })
        {
            Asset.TryGetSet(coloured, out CfIconSet? left).ShouldBeTrue();
            Asset.TryGetSet(gray, out CfIconSet? right).ShouldBeTrue();
            right!.Icons.Count.ShouldBe(left!.Icons.Count, $"'{gray}' has as many positions as '{coloured}'");

            for (int i = 0; i < left.Icons.Count; i++)
            {
                CfIcon colouredIcon = left.Icons[i];
                CfIcon grayIcon = right.Icons[i];

                Geometry(grayIcon).ShouldBe(
                    Geometry(colouredIcon),
                    $"{gray}[{i}] '{grayIcon.Id}' is the same shape as {coloured}[{i}] '{colouredIcon.Id}'");

                grayIcon.Layers.Select(layer => layer.Rgba).Distinct().ShouldBe(
                    [0x808080FFu],
                    $"{gray}[{i}] '{grayIcon.Id}' is drawn in the asset's gray");
            }
        }
    }

    // ---- Id coverage ---------------------------------------------------------------------

    [Fact]
    public void Every_id_a_set_names_is_declared_exactly_once()
    {
        string[] referenced = [.. Fs0410Table.Rows.SelectMany(row => row.Icons).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        foreach (string id in referenced)
        {
            Asset.TryGetIcon(id, out _).ShouldBeTrue($"FS-04 §5.10 names '{id}' and the asset has to declare it");
            Asset.Icons.Count(icon => string.Equals(icon.Id, id, StringComparison.Ordinal)).ShouldBe(1);
        }

        // The distinct union of the table: 75 positions across the twenty sets, 51 distinct glyphs.
        referenced.Length.ShouldBe(51);
        Fs0410Table.Rows.Sum(row => row.Icons.Length).ShouldBe(75);
    }

    [Fact]
    public void The_asset_declares_no_glyph_no_set_reaches()
    {
        // Dead artwork is not harmless: it is geometry nothing renders, so nothing would notice it
        // rotting, and a reviewer reading the asset cannot tell it apart from a set that lost a row.
        var reachable = new HashSet<string>(
            Asset.Sets.SelectMany(set => set.Icons).Select(icon => icon.Id),
            StringComparer.Ordinal);

        Asset.Icons
            .Where(icon => !reachable.Contains(icon.Id))
            .Select(icon => icon.Id)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Icon_ids_are_in_ascending_ordinal_order()
    {
        Asset.Icons.Select(icon => icon.Id).ShouldBe(
            Asset.Icons.Select(icon => icon.Id).Order(StringComparer.Ordinal),
            "the asset is reviewed as a list, so its order has to be one a reader can predict");
    }

    // ---- Colour --------------------------------------------------------------------------

    [Fact]
    public void Every_layer_colour_is_an_opaque_eight_bit_sRGB_value()
    {
        foreach (CfIconLayer layer in Asset.Icons.SelectMany(icon => icon.Layers))
        {
            // Opaque throughout. A translucent glyph would blend with whatever the cell fill under
            // it happens to be — including a colour-scale fill this same rule pass just computed —
            // so the glyph's colour would depend on the data rather than on the asset.
            (layer.Rgba & 0xFFu).ShouldBe(
                0xFFu,
                $"#{layer.Rgba:x8} has alpha {layer.Rgba & 0xFFu}; every glyph layer is opaque");

            // Round-trip through the IR's own form: the loader accepts nothing else, and this says
            // so from the parsed value's side as well as the text's.
            IrColor.TryParse(IrColor.ToHex(layer.Rgba), out uint reparsed).ShouldBeTrue();
            reparsed.ShouldBe(layer.Rgba);
        }
    }

    [Fact]
    public void The_asset_paints_from_one_small_named_palette()
    {
        // Every colour in spec/icons/README.md's table, and nothing else. The point is not the
        // particular values — FS-04 states none, which is what OPEN-15 records — but that a glyph
        // cannot acquire a fifty-third near-red that reads as a different signal at 12 pt.
        uint[] palette =
        [
            0x262626FFu, // black
            0x595959FFu, // grayDark
            0x808080FFu, // gray
            0xA6A6A6FFu, // grayLight
            0xC00000FFu, // red
            0xE87C6CFFu, // lightRed
            0xF0B000FFu, // yellow
            0x008A3EFFu, // green
            0xFFFFFFFFu, // white — the knockout symbol inside a circled glyph
        ];

        Asset.Icons
            .SelectMany(icon => icon.Layers)
            .Select(layer => layer.Rgba)
            .Distinct()
            .Where(rgba => !palette.Contains(rgba))
            .Select(IrColor.ToHex)
            .ShouldBeEmpty();
    }

    // ---- Geometry ------------------------------------------------------------------------

    [Fact]
    public void Every_glyph_is_a_valid_IR_fill_path_at_the_size_FS_04_5_10_draws_it()
    {
        // The gate the geometry will actually meet, run here instead of at emit time: FS-08 §7's
        // path checks over every layer of every glyph, placed in §5.10's 12 pt icon square.
        var box = new IrRect(0.0, 0.0, 12.0, 12.0);

        foreach (CfIcon icon in Asset.Icons)
        {
            IReadOnlyList<IrFillPathOp> ops = icon.ToFillPathOps(box);
            ops.Count.ShouldBe(icon.Layers.Count, $"'{icon.Id}' draws one fill op per layer");

            IReadOnlyList<IrValidationError> errors = IrProbe.Validate([.. ops]);
            errors.ShouldBeEmpty($"'{icon.Id}': {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void Every_glyph_stays_inside_its_own_view_box()
    {
        // The asset's rule rather than the IR's: a path outside 0…1 is valid IR that would draw
        // over the neighbouring cell once the paint site scales it.
        foreach (CfIcon icon in Asset.Icons)
        {
            foreach (double arg in icon.Layers.SelectMany(layer => layer.Path).SelectMany(segment => segment.Args))
            {
                arg.ShouldBeInRange(0.0, 1.0, $"'{icon.Id}' has a coordinate outside FS-04 §5.10's 1×1 box");
            }
        }
    }

    [Fact]
    public void Every_glyph_covers_its_box_rather_than_a_corner_of_it()
    {
        // A cheap tripwire for the failure a grammar check cannot see: a path that parses, validates
        // and draws a speck in one corner. Measured as the bounding box of every layer taken
        // together, which for this artwork is a lower bound on how much of the square is covered.
        foreach (CfIcon icon in Asset.Icons)
        {
            (double width, double height) = Extent(icon);

            Math.Max(width, height).ShouldBeGreaterThan(
                0.7,
                $"'{icon.Id}' spans {width:0.##}×{height:0.##} of its box; nothing here is drawn that small");
            Math.Min(width, height).ShouldBeGreaterThan(
                0.1,
                $"'{icon.Id}' spans {width:0.##}×{height:0.##} of its box; even a bar has thickness");
        }
    }

    [Fact]
    public void Only_the_two_glyphs_that_are_bars_by_definition_are_thinner_than_half_their_box()
    {
        // The bound above has to admit two glyphs whose names ARE thin shapes. dash-yellow sits
        // between a down-triangle and an up-triangle in 3Triangles, where "no change" is exactly
        // what a thin horizontal bar says; exclaim-yellow is a stem over a dot. Naming them here
        // keeps those two exemptions from quietly becoming a licence for the other forty-nine: a
        // glyph that gets squashed by an edit joins this list and reddens.
        Asset.Icons
            .Where(icon => Extent(icon) is { Width: < 0.5 } or { Height: < 0.5 })
            .Select(icon => icon.Id)
            .ShouldBe(["dash-yellow", "exclaim-yellow"]);
    }

    [Fact]
    public void No_curve_in_the_asset_reaches_past_the_shape_it_draws()
    {
        // The two bounds above measure the control hull, and a cubic normally stays strictly inside
        // its own control points — so a glyph could satisfy "spans more than 0.7 of its box" with
        // control points the curve itself never comes near. Nothing here does, and this row is what
        // keeps that so: the asset's curves are circle quadrants, whose control points sit ON the
        // arc's own bounding box rather than outside it. Solved from the derivative rather than
        // sampled, so it is exact and not an argument about tolerance. A glyph that bulges reddens
        // here, and the repair is to make Extent() exact — not to lower the bound it feeds.
        int cubics = 0;

        foreach (CfIcon icon in Asset.Icons)
        {
            foreach (CfIconLayer layer in icon.Layers)
            {
                double x = 0;
                double y = 0;
                double startX = 0;
                double startY = 0;

                foreach (IrPathSeg segment in layer.Path)
                {
                    if (segment.Cmd == 'C')
                    {
                        cubics++;
                        HullIsTheCurvesOwnRange(icon.Id, 'x', x, segment.Args[0], segment.Args[2], segment.Args[4]);
                        HullIsTheCurvesOwnRange(icon.Id, 'y', y, segment.Args[1], segment.Args[3], segment.Args[5]);
                    }

                    (x, y) = segment.Cmd == 'Z' ? (startX, startY) : (segment.Args[^2], segment.Args[^1]);

                    if (segment.Cmd == 'M')
                    {
                        (startX, startY) = (x, y);
                    }
                }
            }
        }

        cubics.ShouldBe(
            94,
            "the number of cubics the Extent() docstring quotes — if the artwork moved, re-read it");
    }

    [Fact]
    public void Placing_a_glyph_maps_the_unit_box_onto_the_square_it_is_given()
    {
        Asset.TryGetIcon("dash-yellow", out CfIcon? dash).ShouldBeTrue();

        // dash-yellow is the one glyph whose geometry is four points of plain arithmetic, so the
        // affine map can be asserted against numbers a reader can check by hand:
        // "M 0.08 0.42 L 0.92 0.42 L 0.92 0.58 L 0.08 0.58 Z" in a 12 pt square at (100, 50).
        IReadOnlyList<IrFillPathOp> ops = dash!.ToFillPathOps(new IrRect(100.0, 50.0, 12.0, 12.0));

        ops.Count.ShouldBe(1);
        ops[0].Rgba.ShouldBe(0xF0B000FFu);
        ops[0].FillRule.ShouldBe(IrFillRule.Nonzero);
        ops[0].Path.Select(segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'Z']);
        ops[0].Path[0].Args.ShouldBe([100.96, 55.04], 1e-9);
        ops[0].Path[1].Args.ShouldBe([111.04, 55.04], 1e-9);
        ops[0].Path[2].Args.ShouldBe([111.04, 56.96], 1e-9);
        ops[0].Path[3].Args.ShouldBe([100.96, 56.96], 1e-9);
        ops[0].Path[4].Args.ShouldBeEmpty();
    }

    [Fact]
    public void Placing_a_glyph_scales_x_by_the_width_and_y_by_the_height()
    {
        // Every other placement assertion here uses FS-04 §5.10's icon SQUARE, where box.W and
        // box.H are the same number — so a width-for-height slip in the affine map is invisible to
        // all of them and to the view-box and extent checks as well. ToFillPathOps takes an IrRect
        // and is the seam the CF paint site calls, so the two axes are pinned on a rectangle where
        // they differ, over an origin that is neither zero nor square.
        Asset.TryGetIcon("dash-yellow", out CfIcon? dash).ShouldBeTrue();

        // "M 0.08 0.42 L 0.92 0.42 L 0.92 0.58 L 0.08 0.58 Z" in a 200 × 20 rect at (100, 50):
        // x = 100 + u·200, y = 50 + v·20, and neither coordinate borrows the other's scale.
        IReadOnlyList<IrFillPathOp> ops = dash!.ToFillPathOps(new IrRect(100.0, 50.0, 200.0, 20.0));

        ops.Count.ShouldBe(1);
        ops[0].Path[0].Args.ShouldBe([116.0, 58.4], 1e-9);
        ops[0].Path[1].Args.ShouldBe([284.0, 58.4], 1e-9);
        ops[0].Path[2].Args.ShouldBe([284.0, 61.6], 1e-9);
        ops[0].Path[3].Args.ShouldBe([116.0, 61.6], 1e-9);
    }

    [Fact]
    public void A_curves_six_arguments_alternate_x_and_y_like_every_other_command()
    {
        // Eighteen of the fifty-one glyphs are drawn with C, whose six arguments are three points.
        // An argument-order slip there produces a different shape that is still perfectly valid IR,
        // so neither the grammar check nor IrValidator would see it — and on a square box a
        // width/height confusion inside the curve would not show either. Both are pinned here.
        Asset.TryGetIcon("circle-red", out CfIcon? circle).ShouldBeTrue();

        // "M 0.94 0.5 C 0.94 0.743 0.743 0.94 0.5 0.94 …" in a 200 × 20 rect at (0, 0).
        IReadOnlyList<IrFillPathOp> ops = circle!.ToFillPathOps(new IrRect(0.0, 0.0, 200.0, 20.0));

        ops[0].Path[0].Cmd.ShouldBe('M');
        ops[0].Path[0].Args.ShouldBe([188.0, 10.0], 1e-9);
        ops[0].Path[1].Cmd.ShouldBe('C');
        ops[0].Path[1].Args.ShouldBe([188.0, 14.86, 148.6, 18.8, 100.0, 18.8], 1e-9);
    }

    [Fact]
    public void Placing_a_glyph_leaves_the_asset_untouched()
    {
        // ToFillPathOps builds fresh segments rather than scaling the asset's own arrays in place;
        // the asset is a process-wide singleton, so mutating it would make the second cell on a
        // sheet render differently from the first.
        Asset.TryGetIcon("circle-red", out CfIcon? icon).ShouldBeTrue();
        double before = icon!.Layers[0].Path[0].Args[0];

        icon.ToFillPathOps(new IrRect(0.0, 0.0, 96.0, 96.0));

        icon.Layers[0].Path[0].Args[0].ShouldBe(before);
    }

    [Theory]
    [InlineData(double.NaN, 0.0, 12.0, 12.0)]
    [InlineData(0.0, double.PositiveInfinity, 12.0, 12.0)]
    [InlineData(0.0, 0.0, -1.0, 12.0)]
    [InlineData(0.0, 0.0, 12.0, -1.0)]
    [InlineData(0.0, 0.0, double.NaN, 12.0)]
    [InlineData(0.0, 0.0, 12.0, double.PositiveInfinity)]
    public void Placing_a_glyph_in_an_impossible_square_is_refused(double x, double y, double w, double h)
    {
        Asset.TryGetIcon("circle-red", out CfIcon? icon).ShouldBeTrue();

        Should.Throw<ArgumentOutOfRangeException>(() => icon!.ToFillPathOps(new IrRect(x, y, w, h)));
    }

    // ---- Resolution ----------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("3TrafficLights3")]
    [InlineData("6Arrows")]
    [InlineData("NoSuchSet")]
    public void An_unknown_set_name_does_not_resolve(string name)
    {
        // FS-04 §5.10: "Unknown set name → rule not applied, W2508". The refusal is this method's;
        // raising the warning is the evaluation front's.
        Asset.TryGetSet(name, out CfIconSet? set).ShouldBeFalse();
        set.ShouldBeNull();
    }

    [Theory]
    [InlineData("3trafficlights1")]
    [InlineData("3TRAFFICLIGHTS1")]
    [InlineData("3TrafficLights1 ")]
    public void Set_lookup_is_ordinal_and_case_sensitive(string name)
    {
        // @iconSet is an XSD enumeration: '3trafficlights1' is not one of its values, so a producer
        // that writes it has written something this module cannot interpret rather than a
        // differently-cased spelling of something it can.
        Asset.TryGetSet(name, out _).ShouldBeFalse();
        Asset.TryGetSet("3TrafficLights1", out _).ShouldBeTrue();
    }

    [Fact]
    public void An_unknown_icon_id_does_not_resolve()
    {
        Asset.TryGetIcon("arrow-up-purple", out CfIcon? icon).ShouldBeFalse();
        icon.ShouldBeNull();
    }

    [Fact]
    public void Lookups_reject_null_rather_than_answering_for_it()
    {
        Should.Throw<ArgumentNullException>(() => Asset.TryGetSet(null!, out _));
        Should.Throw<ArgumentNullException>(() => Asset.TryGetIcon(null!, out _));
    }

    // ---- The bundle ----------------------------------------------------------------------

    [Fact]
    public void The_embedded_resource_is_byte_for_byte_the_committed_spec_file()
    {
        // FS-04 §5.10 declares spec/icons/cf-icons.json normative. This is what makes that true of
        // the bytes the engine renders from rather than only of the file in the tree: the csproj
        // pulls the asset in from spec/, and if that item is ever changed to a copy under src/ the
        // two would drift and only this assertion would notice.
        CfIcons.ReadResource().ShouldBe(File.ReadAllBytes(RepoPaths.CfIconAsset));
    }

    [Fact]
    public void The_resource_name_is_the_one_the_csproj_states()
    {
        CfIcons.ResourceName.ShouldBe("Rendlio.Layout.cf-icons.json");
        typeof(CfIcons).Assembly.GetManifestResourceNames().ShouldContain(CfIcons.ResourceName);
    }

    [Fact]
    public void Reading_the_asset_twice_gives_the_same_glyphs_in_the_same_order()
    {
        // DEVELOPMENT §2.4's determinism check at this layer: the parse is a pure function of
        // the bytes, so two reads agree on ids, colours, layer order and every coordinate.
        byte[] bytes = CfIcons.ReadResource();

        Describe(CfIconAsset.Parse(bytes, "first")).ShouldBe(Describe(CfIconAsset.Parse(bytes, "second")));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Reading_the_asset_under_a_host_culture_that_spells_numbers_differently_gives_the_same_glyphs(
        string culture)
    {
        // Determinism across HOSTS, which the two-reads check above cannot see: both of its reads
        // happen under whatever culture the runner has. Every coordinate in the asset is a decimal
        // fraction, and the same file must produce the same artwork on a German desk as on an
        // American one — so the one thing this asserts is that the ambient culture cannot move a
        // single number. de-DE and fr-FR both write the decimal separator as a comma.
        byte[] bytes = CfIcons.ReadResource();
        string invariantRead = Describe(CfIconAsset.Parse(bytes, "invariant"));

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The control: without it this passes on a host where installing the culture does
            // nothing, which is exactly what InvariantGlobalization does — and this project opts out
            // of it (see the csproj) for CfTextFoldTests' sake, so the opt-out is load-bearing here
            // too. This is the parse the reader would perform had it lost its explicit
            // InvariantCulture, spelt with the same NumberStyles, and under these cultures it fails.
            double.TryParse(
                "0.75",
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture,
                out _).ShouldBeFalse($"'{culture}' does not read '0.75' as this host has it");

            Describe(CfIconAsset.Parse(bytes, "hostile")).ShouldBe(invariantRead);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Every_coordinate_in_the_asset_is_written_in_exactly_one_spelling()
    {
        // A normative asset has to be diffable as artwork: two textually different files must not
        // draw the same picture, or a review of the diff is not a review of the change. The path
        // grammar gets most of the way there by refusing exponents, a leading '+' and an elided
        // integer part — but it accepts redundant zeros ("0.50", "00.5"), which are the same
        // geometry under another name. Each coordinate is therefore held to the shortest text that
        // round-trips its own value, which is one spelling per number and no other.
        using var document = JsonDocument.Parse(CfIcons.ReadResource());

        foreach (JsonElement icon in document.RootElement.GetProperty("icons").EnumerateArray())
        {
            string id = icon.GetProperty("id").GetString()!;
            foreach (JsonElement layer in icon.GetProperty("layers").EnumerateArray())
            {
                string path = layer.GetProperty("path").GetString()!;
                foreach (string token in path.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (token is "M" or "L" or "C" or "Z")
                    {
                        continue;
                    }

                    double value = double.Parse(token, CultureInfo.InvariantCulture);
                    token.ShouldBe(
                        value.ToString(CultureInfo.InvariantCulture),
                        $"'{id}' spells {token} with a zero that changes nothing it draws");
                }
            }
        }
    }

    // ---- Refusals ------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(MalformedAssets))]
    public void A_malformed_asset_is_refused_at_the_parse(string json, string expected)
    {
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(
            () => CfIconAsset.Parse(Encoding.UTF8.GetBytes(json), "probe"));

        thrown.Message.ShouldContain(expected);
        thrown.Message.ShouldContain("probe", Case.Sensitive);
    }

    /// <summary>The one icon the probe document declares, as JSON.</summary>
    private const string Icon0 =
        """{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L 1 0 L 1 1 Z" }] }""";

    /// <summary>The one set the probe document declares, as JSON.</summary>
    private const string Set0 = """{ "name": "S", "icons": ["a"] }""";

    /// <summary>FS-04 §5.10's 1×1 view box, as JSON.</summary>
    private const string ViewBox0 = """{ "w": 1, "h": 1 }""";

    private const string Icons0 = $"[{Icon0}]";
    private const string Sets0 = $"[{Set0}]";

    public static TheoryData<string, string> MalformedAssets()
    {
        const string Path0 = "M 0 0 L 1 0 L 1 1 Z";

        return new TheoryData<string, string>
        {
            { "[]", "the root is not an object" },
            { "{ not json", "it is not well-formed JSON" },

            // The two JSON dialect settings the reader narrows on purpose. Both are otherwise the
            // accepted probe document, so each one shows that the setting — not some other defect —
            // is what refuses it. A normative asset may have exactly one spelling: a trailing comma
            // and a comment are both places an edit can leave residue that changes nothing a reader
            // sees, and neither the shape checks nor the path grammar would ever notice.
            { Asset0(extra: ","), "it is not well-formed JSON" },
            { Asset0(extra: " /* prose does not belong in the asset */"), "it is not well-formed JSON" },
            { Asset0(version: 2), "assetVersion is 2" },
            { Asset0(viewBox: """{ "w": 2, "h": 1 }"""), "viewBox is 2×1" },
            { Asset0(viewBox: """{ "w": 1, "h": 1, "d": 1 }"""), "unknown member 'd'" },
            { Asset0(extra: """, "colours": []"""), "unknown member 'colours'" },
            {
                Asset0(icons: $$"""{ "id": "b", "layers": [{ "fillRgba": "#000000ff", "path": "{{Path0}}" }] }, { "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "{{Path0}}" }] }"""),
                "does not sort strictly after"
            },
            {
                Asset0(icons: $$"""{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "{{Path0}}" }] }, { "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "{{Path0}}" }] }"""),
                "does not sort strictly after"
            },
            { Asset0(icons: """{ "id": "A", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L 1 0 L 1 1 Z" }] }"""), "an icon id is lowercase letters" },
            { Asset0(icons: """{ "id": "a--b", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L 1 0 L 1 1 Z" }] }"""), "an icon id is lowercase letters" },
            { Asset0(icons: """{ "id": "a", "layers": [] }"""), "layers is empty" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#00000f", "path": "M 0 0 L 1 0 L 1 1 Z" }] }"""), "expected '#rrggbbaa'" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#00FF00FF", "path": "M 0 0 L 1 0 L 1 1 Z" }] }"""), "the canonical spelling of that colour is '#00ff00ff'" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 l 1 1" }] }"""), "is not an IR path" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L 1.5 0 L 1 1 Z" }] }"""), "leaves the view box: 1.5 is outside" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L -0.5 0 L 1 1 Z" }] }"""), "leaves the view box: -0.5 is outside" },
            { Asset0(icons: """{ "id": "a", "layers": [{ "fillRgba": "#000000ff", "path": "M 0 0 L 1 0 L 1 1 Z", "z": 1 }] }"""), "unknown member 'z'" },
            { Asset0(sets: """{ "name": "S", "icons": ["nope"] }"""), "names icon 'nope' at position 0" },
            { Asset0(sets: """{ "name": "S", "icons": [] }"""), "names no icons" },
            { Asset0(sets: """{ "name": "S", "icons": ["a"] }, { "name": "S", "icons": ["a"] }"""), "which an earlier set already uses" },
            { Asset0(sets: ""), "'sets' is empty" },
            { Asset0(icons: ""), "'icons' is empty" },

            // Each of the four root members, absent and then present with the wrong JSON type.
            // Asset0 cannot express either shape — it always writes all four members and always
            // wraps `icons` and `sets` in an array — so these guards are the part of the reader
            // nothing above reaches. An absent member is the likelier of the two in a hand-edited
            // asset: it is what a deleted line leaves behind, and every one of them would
            // otherwise be a NullReferenceException or a silently empty table much later.
            { Root0(assetVersion: null), "the root.assetVersion is missing or is not a 32-bit integer" },
            { Root0(assetVersion: "\"1\""), "the root.assetVersion is missing or is not a 32-bit integer" },
            { Root0(assetVersion: "1.5"), "the root.assetVersion is missing or is not a 32-bit integer" },
            { Root0(viewBox: null), "'viewBox' is missing or is not an object" },
            { Root0(viewBox: "1"), "'viewBox' is missing or is not an object" },
            { Root0(icons: null), "'icons' is missing or is not an array" },
            { Root0(icons: Icon0), "'icons' is missing or is not an array" },
            { Root0(sets: null), "'sets' is missing or is not an array" },
            { Root0(sets: Set0), "'sets' is missing or is not an array" },
        };
    }

    /// <summary>
    /// A minimal well-formed asset — one icon <c>a</c>, one set <c>S</c> — with one part swapped out.
    /// Every refusal case above is this document plus exactly one defect, so the message it produces
    /// is attributable to that defect and to nothing else.
    /// </summary>
    private static string Asset0(
        int version = 1,
        string viewBox = ViewBox0,
        string? icons = null,
        string? sets = null,
        string extra = "")
    {
        icons ??= Icon0;
        sets ??= Set0;
        return $$"""
            { "assetVersion": {{version}}, "viewBox": {{viewBox}}, "icons": [{{icons}}], "sets": [{{sets}}]{{extra}} }
            """;
    }

    /// <summary>
    /// The same document <see cref="Asset0"/> writes, composed one root member at a time. A member
    /// given <see langword="null"/> is left out of the document entirely, and each one is a raw JSON
    /// value rather than a typed argument — so a case can omit a member or give it the wrong type,
    /// neither of which <see cref="Asset0"/> can express. Still exactly one defect per case: the
    /// other three members are what the accepted document has.
    /// </summary>
    private static string Root0(
        string? assetVersion = "1",
        string? viewBox = ViewBox0,
        string? icons = Icons0,
        string? sets = Sets0)
    {
        (string Name, string? Value)[] members =
        [
            ("assetVersion", assetVersion),
            ("viewBox", viewBox),
            ("icons", icons),
            ("sets", sets),
        ];

        return "{ " + string.Join(
            ", ",
            members.Where(static member => member.Value is not null)
                   .Select(static member => $"\"{member.Name}\": {member.Value}"))
            + " }";
    }

    [Fact]
    public void The_minimal_probe_document_the_refusal_cases_mutate_is_itself_accepted()
    {
        // Without this, a refusal case could be passing because of a defect the harness introduced
        // rather than the one it names — every "malformed" message above would still appear.
        var parsed = CfIconAsset.Parse(Encoding.UTF8.GetBytes(Asset0()), "probe");

        parsed.Icons.Length.ShouldBe(1);
        parsed.Sets.Length.ShouldBe(1);
        parsed.TryGetSet("S", out CfIconSet? set).ShouldBeTrue();
        set!.Icons[0].Id.ShouldBe("a");
    }

    [Fact]
    public void The_member_wise_probe_document_is_the_same_asset_as_the_minimal_one()
    {
        // The control arm for the nine root-member cases, and the tie between the two builders: if
        // Root0's defaults ever drifted from Asset0's, those cases would be refusing a document
        // that was already malformed for a second reason and would say so about the wrong member.
        // Compared as parsed assets rather than as text, because the two spell their whitespace
        // differently and none of the reader's rules is about whitespace.
        Describe(CfIconAsset.Parse(Encoding.UTF8.GetBytes(Root0()), "probe"))
            .ShouldBe(Describe(CfIconAsset.Parse(Encoding.UTF8.GetBytes(Asset0()), "probe")));
    }

    [Fact]
    public void Nesting_deeper_than_the_readers_depth_limit_is_refused_at_the_JSON_parse()
    {
        // MaxJsonDepth is the third narrowing the reader makes on purpose and the only one left
        // unexecuted. Pinned as the SAME defect at two depths rather than against the BCL's wording
        // for a depth overflow, which is not this repo's string to hold: shallow, the extra member
        // survives JsonDocument and is refused for what it is; deep, JsonDocument stops first. Raise
        // the limit back to System.Text.Json's default 64 and the second row reads like the first.
        string shallow = Asset0(extra: """, "deep": [[[1]]]""");
        string deep = Asset0(extra: """, "deep": [[[[[[[[[[1]]]]]]]]]]""");

        Should.Throw<InvalidOperationException>(() => CfIconAsset.Parse(Encoding.UTF8.GetBytes(shallow), "probe"))
            .Message.ShouldContain("unknown member 'deep'");
        Should.Throw<InvalidOperationException>(() => CfIconAsset.Parse(Encoding.UTF8.GetBytes(deep), "probe"))
            .Message.ShouldContain("it is not well-formed JSON");
    }

    // ---- Helpers -------------------------------------------------------------------------

    /// <summary>
    /// The icon ids one row of FS-04 §5.10's table names: the comma-separated list it prints, or —
    /// for a row tabulated by reference as "same shapes, gray" — the ids of the coloured row above
    /// it with §5.10's stated colour substitution applied. Anything else in a cell fails the id
    /// shape below rather than being quietly accepted, so a shorthand this reader does not know is
    /// a red row and not a silently empty one.
    /// </summary>
    /// <param name="cell">The row's second column, trimmed.</param>
    /// <param name="set">The row's set name, the <c>(x14)</c> marker already removed.</param>
    /// <param name="earlier">The rows read so far, which a by-reference row refers back into.</param>
    /// <returns>The row's ids, lowest → highest.</returns>
    private static string[] Fs0410Ids(string cell, string set, List<(string Set, string[] Icons)> earlier)
    {
        if (cell == "same shapes, gray")
        {
            set.EndsWith("Gray", StringComparison.Ordinal).ShouldBeTrue(
                $"§5.10 tabulates '{set}' by reference, and only a '…Gray' row has a row to refer to");

            string coloured = set[..^"Gray".Length];
            int source = earlier.FindIndex(row => string.Equals(row.Set, coloured, StringComparison.Ordinal));
            source.ShouldBeGreaterThanOrEqualTo(
                0,
                $"§5.10's '{set}' is 'same shapes, gray' as '{coloured}', which is not tabulated above it");

            return [.. earlier[source].Icons.Select(Grayed)];
        }

        string[] ids = [.. cell.Split(',').Select(static entry => WithoutAside(entry.Trim()))];
        foreach (string id in ids)
        {
            id.ShouldNotBeEmpty($"'{set}' has an empty icon id in §5.10");
            id.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-').ShouldBeTrue(
                $"'{id}' is not an icon id — §5.10's cell for '{set}' says something this reader does not understand");
        }

        return ids;
    }

    /// <summary>
    /// §5.10's stated substitution for its two by-reference rows: the <c>-red</c>/<c>-yellow</c>/
    /// <c>-green</c> suffix replaced by <c>-gray</c>, exactly as <c>3ArrowsGray</c> spells out
    /// against <c>3Arrows</c>.
    /// </summary>
    /// <param name="id">A coloured icon id.</param>
    /// <returns>The gray id.</returns>
    private static string Grayed(string id)
    {
        int dash = id.LastIndexOf('-');
        string colour = dash < 0 ? id : id[dash..];

        return colour is "-red" or "-yellow" or "-green"
            ? string.Concat(id.AsSpan(0, dash), "-gray")
            : throw new InvalidOperationException(
                $"'{id}' has no -red/-yellow/-green suffix for FS-04 §5.10's substitution to replace.");
    }

    /// <summary>
    /// One §5.10 cell entry without its parenthetical aside — <c>light-green (rimmed)</c> describes
    /// the glyph, and the id is the part before it.
    /// </summary>
    /// <param name="entry">One comma-separated entry, trimmed.</param>
    /// <returns>The id alone.</returns>
    private static string WithoutAside(string entry)
    {
        int aside = entry.IndexOf(" (", StringComparison.Ordinal);
        return aside < 0 ? entry : entry[..aside];
    }

    /// <summary>
    /// How much of its 1×1 box one glyph spans, as the bounding box of every coordinate in every
    /// layer, curve control points included. Counting them can read larger than what is drawn, which
    /// is the conservative direction for the under-0.5 thin list above (a glyph this call calls thin
    /// really is one) and the permissive direction for the over-0.7 bound (control points a curve
    /// stays inside could in principle satisfy it on their own). For this asset the gap is nil, and
    /// measured rather than assumed: solving the derivative of each of its 94 cubics gives back the
    /// control hull exactly, in both axes, for all 51 glyphs — the curves here are circle quadrants,
    /// whose control points sit on the arc's own bounding box. That is not left as an observation:
    /// <c>No_curve_in_the_asset_reaches_past_the_shape_it_draws</c> holds all 94 of them to it, so a
    /// glyph that bulges reddens there rather than quietly weakening the bound here.
    /// </summary>
    private static (double Width, double Height) Extent(CfIcon icon)
    {
        double[] xs = [.. Coordinates(icon, even: true)];
        double[] ys = [.. Coordinates(icon, even: false)];
        return (xs.Max() - xs.Min(), ys.Max() - ys.Min());
    }

    /// <summary>
    /// Asserts, for one axis of one cubic, that the interval its four control values span is the
    /// interval the curve itself covers. B(t) is a cubic in t, so its extremes over [0,1] are the
    /// two endpoints plus whichever roots of the quadratic B'(t) fall strictly inside — closed
    /// form, so the only slack is the last bit or two of two orders of the same arithmetic.
    /// </summary>
    private static void HullIsTheCurvesOwnRange(string id, char axis, double p0, double p1, double p2, double p3)
    {
        double[] hull = [p0, p1, p2, p3];
        double low = Math.Min(p0, p3);
        double high = Math.Max(p0, p3);

        // B'(t) written as a·t² + b·t + c.
        double a = 3 * (-p0 + (3 * p1) - (3 * p2) + p3);
        double b = 6 * (p0 - (2 * p1) + p2);
        double c = 3 * (p1 - p0);

        foreach (double t in StationaryPoints(a, b, c))
        {
            if (t is <= 0 or >= 1)
            {
                continue;
            }

            double u = 1 - t;
            double at = (u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3);
            low = Math.Min(low, at);
            high = Math.Max(high, at);
        }

        low.ShouldBe(hull.Min(), 1e-12, $"'{id}' has a cubic reaching further in -{axis} than it draws");
        high.ShouldBe(hull.Max(), 1e-12, $"'{id}' has a cubic reaching further in +{axis} than it draws");
    }

    /// <summary>The real roots of <c>a·t² + b·t + c</c>, the degenerate cases included.</summary>
    private static IEnumerable<double> StationaryPoints(double a, double b, double c)
    {
        if (Math.Abs(a) < 1e-12)
        {
            if (Math.Abs(b) >= 1e-12)
            {
                yield return -c / b;
            }

            yield break;
        }

        double discriminant = (b * b) - (4 * a * c);
        if (discriminant < 0)
        {
            yield break;
        }

        double root = Math.Sqrt(discriminant);
        yield return (-b + root) / (2 * a);
        yield return (-b - root) / (2 * a);
    }

    /// <summary>Every x (or y) coordinate of every layer of one glyph.</summary>
    private static IEnumerable<double> Coordinates(CfIcon icon, bool even) =>
        icon.Layers
            .SelectMany(layer => layer.Path)
            .SelectMany(segment => segment.Args.Where((_, i) => (i % 2 == 0) == even));

    /// <summary>One glyph's geometry as text, so two glyphs can be compared as shapes.</summary>
    private static string Geometry(CfIcon icon) => string.Join(
        " | ",
        icon.Layers.Select(layer => string.Join(
            " ",
            layer.Path.Select(segment => segment.Cmd + string.Concat(
                segment.Args.Select(arg => FormattableString.Invariant($" {arg}")))))));

    /// <summary>The whole asset as text — ids, colours, layer order and every coordinate.</summary>
    private static string Describe(CfIconAsset asset) => string.Join(
        "\n",
        asset.Icons
            .Select(icon => icon.Id + " " + Geometry(icon) + " " + string.Join(",", icon.Layers.Select(layer => IrColor.ToHex(layer.Rgba))))
            .Concat(asset.Sets.Select(set => set.Name + " " + string.Join(",", set.Icons.Select(icon => icon.Id)))));
}
