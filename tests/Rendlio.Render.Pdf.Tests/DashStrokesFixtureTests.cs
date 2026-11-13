using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/dash-strokes</c> — the golden content stream for FS-07 §4's three paint
/// rows that are not a rectangle: <c>FillPath</c>, <c>StrokePath</c> and <c>Line</c>.
/// </summary>
/// <remarks>
/// <para>
/// Provenance is <c>PDF/clip-nesting</c>'s and the README says so too: the golden was produced by
/// this emitter and read by eye against §4's table. What a golden alone pins is that the emitter
/// keeps producing what a human once checked; it stays green if someone edits the emitter and the
/// golden into agreeing on something wrong, and it says nothing about <em>which</em> property broke
/// when it fails.
/// </para>
/// <para>
/// So the structural assertions below are checked against the <b>input</b> and, for the cap and
/// join operands, against <b>FS-07 §4's own six-row table read out of the FS file</b> — the one
/// oracle in this fixture that is not something this repository wrote. FS-07 OPEN-5 resolved to
/// honouring all three caps and all three joins with no report entry, so an emitter that narrowed
/// them would be unfaithful <em>and</em> silent (FS-00 §10); the operand check is what would catch
/// it, and it would catch it even if the golden had been regenerated from the narrowed emitter.
/// </para>
/// </remarks>
public sealed class DashStrokesFixtureTests
{
    /// <summary>FS-07 §4's cap/join operand table, as Markdown rows: <c>| `cap: "butt"` | `0 J` | … |</c>.</summary>
    private static readonly Regex CapJoinRow = new(
        "^\\| `(?<field>cap|join): \"(?<token>[a-z]+)\"` \\| `(?<digit>[0-9]) (?<op>[Jj])` \\|",
        RegexOptions.CultureInvariant);

    [Fact]
    public void Playing_the_input_reproduces_the_golden_content_stream()
    {
        // The load-bearing assertion. Played through IrPlayback rather than op by op, so what is
        // pinned is the sequence FS-07 §1's playback order produces — the one the engine will use.
        string produced = Play();

        string golden = Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesGolden));

        Assert.Equal(golden, produced);
    }

    [Fact]
    public void The_bytes_the_seam_returns_are_the_goldens_bytes()
    {
        // Decoded text is the readable half of the claim; what a PDF stream object carries is bytes,
        // and the step between them is where a BOM or a non-ASCII byte would enter without changing
        // a character.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesGolden);

        Assert.Equal(golden, PlayBytes());
    }

    [Fact]
    public void Playing_the_input_twice_produces_byte_identical_streams()
    {
        // FS-07 §8's acceptance clause: "every fixture is emitted twice and byte-compared". The
        // golden comparison re-reads one committed file and cannot make this statement.
        byte[] first = PlayBytes();
        byte[] second = PlayBytes();

        Assert.Equal(first, second);
        Assert.NotEmpty(first);
    }

    [Fact]
    public void Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden()
    {
        // This fixture is where a culture leak would do the most damage: a comma-decimal host turns
        // `[9 4.5] 0 d` into `[9 4,5] 0 d`, which is a three-element dash array, and `4.25 w` into
        // `4,25 w`, which is an operand count error a viewer reports against the whole stream.
        byte[] golden = SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesGolden);

        HostileCulture.Run(() => Assert.Equal(golden, PlayBytes()));
    }

    [Fact]
    public void The_golden_is_committed_with_LF_endings_and_no_BOM()
    {
        byte[] bytes = SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesGolden);

        Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    [Fact]
    public void The_golden_opens_with_the_FS_07_flip_prefix_for_the_inputs_own_page_height()
    {
        // Read out of the input rather than restated, so a fixture edited to a different page size
        // cannot leave a stale prefix in the golden.
        Assert.Equal(PdfContentWriter.FlipPrefix(Page().HeightPt), Lines()[0]);
        Assert.Equal("1 0 0 -1 0 288 cm", Lines()[0]);
    }

    [Fact]
    public void Every_stroke_op_writes_the_cap_and_join_operands_FS_07_4s_table_gives_its_own_values()
    {
        // The fixture's reason for existing. FS-07 OPEN-5 resolved to drawing the op's own cap and
        // join, so the operand is a function of the input — and the function is read out of the FS
        // rather than restated here, because a table copied into a test agrees with an emitter that
        // copied it the same wrong way.
        Dictionary<string, string> table = CapJoinOperands();
        string[] stateLines = [.. Lines().Where(line => line.EndsWith(" 10 M", StringComparison.Ordinal))];

        List<string> expected = [];
        foreach (IrOp op in Page().Ops)
        {
            // FS-08 §3.1 gives `line` no cap and no join, so §4's Line row draws the shared
            // constants; a strokePath draws what it carries. Every other op paints no stroke.
            (IrLineCap Cap, IrLineJoin Join)? state = op switch
            {
                IrStrokePathOp path => (path.Cap, path.Join),
                IrLineOp => (EmitterStrokeState.LineOpCap, EmitterStrokeState.LineOpJoin),
                _ => null,
            };

            if (state is { } paint)
            {
                expected.Add(
                    table["cap:" + Token(paint.Cap)] + " J "
                    + table["join:" + Token(paint.Join)] + " j 10 M");
            }
        }

        Assert.Equal(expected, stateLines);

        // And the check has to have compared something: five stroke ops, and every operand the six
        // rows of §4's table can produce is among them.
        Assert.Equal(5, stateLines.Length);
        Assert.Equal(3, stateLines.Select(line => line[..3]).Distinct().Count());
        Assert.Equal(3, stateLines.Select(line => line[4..7]).Distinct().Count());
    }

    [Fact]
    public void The_input_carries_all_three_caps_and_all_three_joins()
    {
        // FS-07's Fixtures row for this fixture asks for exactly this, and the operand assertion
        // above is only as broad as the input is: a fixture edited down to one cap would still pass
        // it while proving a third of what its own row claims.
        List<IrStrokePathOp> strokes = [.. Page().Ops.OfType<IrStrokePathOp>()];

        Assert.Equal(Enum.GetValues<IrLineCap>(), [.. strokes.Select(stroke => stroke.Cap).Order()]);
        Assert.Equal(Enum.GetValues<IrLineJoin>(), [.. strokes.Select(stroke => stroke.Join).Order()]);
    }

    [Fact]
    public void A_line_op_writes_the_two_shared_constants_and_not_the_previous_ops_values()
    {
        // §4's Line row takes EmitterStrokeState's two constants because FS-08 §3.1 puts neither on
        // the op. The op before each `line` here is a strokePath at square/bevel and a `line` at
        // butt/miter respectively, so an emitter that left the paint as the previous op set it
        // would write `2 J 2 j` for the first of them — one display list, two renderings.
        string[] lines = Lines();

        int[] lineOpAt = [.. Enumerable.Range(0, lines.Length).Where(i => lines[i].EndsWith(" l S", StringComparison.Ordinal))];

        Assert.Equal(2, lineOpAt.Length);
        Assert.All(lineOpAt, i => Assert.Contains("0 J 0 j 10 M", lines[..i], StringComparer.Ordinal));

        // The state line immediately above each `m … l S` is the one that painted it.
        Assert.All(lineOpAt, i => Assert.Equal("0 J 0 j 10 M", lines[i - 1]));
    }

    [Fact]
    public void Every_stroke_writes_the_miter_limit_and_no_op_writes_a_second_one()
    {
        // FS-08 §3.1 puts no miter limit on either op, so §4's `10 M` is fixed for both — read from
        // EmitterStrokeState, which is also where FS-07 §11's raster paint reads it, so the two
        // back-ends cannot drift apart on a constant one of them spelled twice.
        string suffix = " " + EmitterStrokeState.MiterLimit.ToString("0.####", CultureInfo.InvariantCulture) + " M";

        Assert.Equal(" 10 M", suffix);
        Assert.Equal(
            Page().Ops.Count(op => op is IrStrokePathOp or IrLineOp),
            Lines().Count(line => line.EndsWith(suffix, StringComparison.Ordinal)));
    }

    [Fact]
    public void Every_stroke_writes_a_dash_operator_at_phase_zero_and_a_solid_one_writes_the_empty_array()
    {
        // A dash array reaches the stream verbatim — ISO 32000-1 §8.4.3.6 cycles through it, so an
        // odd-length array needs no doubling on this side even though the raster back-end doubles
        // it for Skia. A solid stroke writes `[] 0 d`, which is that clause's own spelling of an
        // unbroken line: the dash is a graphics-state parameter, so omitting the operator would
        // leave the previous stroke's pattern standing — measured, in Chrome, on this fixture's own
        // page, where op 6 came out dashed in op 5's pattern.
        string[] dashLines = [.. Lines().Where(line => line.EndsWith(" 0 d", StringComparison.Ordinal))];

        List<string> expected =
        [
            .. Page().Ops
                .Select(op => op switch
                {
                    IrStrokePathOp stroke => (Stroke: true, stroke.Dash),
                    IrLineOp line => (Stroke: true, line.Dash),
                    _ => (Stroke: false, Dash: null),
                })
                .Where(op => op.Stroke)
                .Select(op => op.Dash is null
                    ? "[] 0 d"
                    : "[" + string.Join(' ', op.Dash.Select(Operand)) + "] 0 d"),
        ];

        Assert.Equal(expected, dashLines);
        Assert.Equal(
            ["[9 12] 0 d", "[] 0 d", "[12 15 3 15] 0 d", "[9 4.5 1.5] 0 d", "[] 0 d"],
            dashLines);

        // Two of the five stroke ops are solid, and they are what makes the reset checkable: a
        // fixture where every stroke was dashed would pass an emitter that never wrote `[]`.
        Assert.Equal(2, Page().Ops.Count(op => op is IrStrokePathOp { Dash: null } or IrLineOp { Dash: null }));
    }

    [Fact]
    public void Each_dashed_strokes_gaps_are_wider_than_its_own_cap_projection()
    {
        // A round or square cap projects half the stroke width past each end of every dash, so a
        // gap narrower than the stroke width is closed by the caps on either side of it and the
        // stroke renders solid. That is not a defect — it is what those caps mean — but a fixture
        // whose dashes are invisible for that reason has stopped testing its own subject, and this
        // page's first draft had exactly that: a 6 pt stroke with 3 pt gaps under a square cap, and
        // a 6 pt stroke with 4.5 pt gaps under a round one. Both looked solid in Chrome.
        int checked_ = 0;

        foreach (IrOp op in Page().Ops)
        {
            (IReadOnlyList<double>? Dash, double WidthPt, IrLineCap Cap)? stroke = op switch
            {
                IrStrokePathOp path => (path.Dash, path.WidthPt, path.Cap),
                IrLineOp line => (line.Dash, line.WidthPt, EmitterStrokeState.LineOpCap),
                _ => null,
            };

            if (stroke is not { Dash: { } dash })
            {
                continue;
            }

            // A butt cap ends at the endpoint; the other two project half the stroke width, once
            // from each side of a gap.
            double projection = stroke.Value.Cap == IrLineCap.Butt ? 0.0 : stroke.Value.WidthPt;

            // ISO 32000-1 §8.4.3.6 alternates on/off through the array and then repeats it, so an
            // even-length array's gaps are its odd indices and an odd-length array's are all of
            // them — every entry is an "off" length on the second pass.
            bool everyEntryIsAGap = (dash.Count & 1) == 1;

            for (int i = 0; i < dash.Count; i++)
            {
                if (!everyEntryIsAGap && (i & 1) == 0)
                {
                    continue;
                }

                Assert.True(
                    dash[i] > projection,
                    $"{op.Op}'s gap of {dash[i]} pt is not wider than the {projection} pt two "
                    + $"{stroke.Value.Cap} caps project into it");
                checked_++;
            }
        }

        // Three dashed ops — one gap in [9 12], two in [12 15 3 15], three in the odd-length
        // [9 4.5 1.5] where every entry is a gap on the second pass — and the loop has to have
        // reached all six.
        Assert.Equal(3, Page().Ops.Count(op => op is IrStrokePathOp { Dash: not null } or IrLineOp { Dash: not null }));
        Assert.Equal(6, checked_);
    }

    [Fact]
    public void The_two_fill_rules_reach_the_stream_as_f_and_f_star()
    {
        // PDF has no operand for the winding rule, it has two operators, so the `*` is the whole of
        // the difference. Taken from the input's own fillRule values, in op order.
        List<string> expected =
        [
            .. Page().Ops.OfType<IrFillPathOp>()
                .Select(fill => fill.FillRule == IrFillRule.Nonzero ? "f" : "f*"),
        ];

        Assert.Equal(expected, [.. Lines().Where(line => line is "f" or "f*")]);
        Assert.Equal(["f", "f*"], expected);
    }

    [Fact]
    public void Each_fillPath_is_self_intersecting_so_the_two_operators_are_different_pixels()
    {
        // What keeps `f` and `f*` from being two spellings of one picture. Both subpaths are
        // pentagrams, whose centre has winding number 2 and crossing count 4: inside under nonzero,
        // outside under even-odd. On a convex path the two operators paint identically and a golden
        // with them swapped would still look right — which is why the fixture's fill paths are not
        // convex, and why this is asserted about the geometry rather than about the letter.
        List<IrFillPathOp> fills = [.. Page().Ops.OfType<IrFillPathOp>()];

        Assert.Equal(2, fills.Count);
        Assert.All(fills, fill =>
        {
            (double x, double y)[] polygon = Polygon(fill.Path);
            (double x, double y) centre = Centroid(polygon);

            Assert.Equal(2, Math.Abs(Winding(centre, polygon)));
            Assert.Equal(0, Crossings(centre, polygon) % 2);
        });
    }

    [Fact]
    public void Path_construction_is_one_operator_per_segment_in_FS_08s_four_command_subset()
    {
        // §4's path rows build the path from FS-08 §3.1's four commands and nothing else:
        // M -> m, L -> l, C -> c, Z -> h. One construction operator per segment, in segment order,
        // so a dropped or duplicated segment shows here rather than as a wrong-shaped page.
        List<string> expected =
        [
            .. Page().Ops
                .SelectMany(op => op switch
                {
                    IrFillPathOp fill => fill.Path,
                    IrStrokePathOp stroke => stroke.Path,
                    _ => (IReadOnlyList<IrPathSeg>)[],
                })
                .Select(segment => segment.Cmd switch
                {
                    'M' => "m",
                    'L' => "l",
                    'C' => "c",
                    _ => "h",
                }),
        ];

        List<string> produced =
        [
            .. Lines()
                .Where(line => line is "h" || line.EndsWith(" m", StringComparison.Ordinal)
                    || line.EndsWith(" l", StringComparison.Ordinal)
                    || line.EndsWith(" c", StringComparison.Ordinal))
                .Select(line => line is "h" ? "h" : line[^1..]),
        ];

        Assert.Equal(expected, produced);

        // All four commands are exercised, and the operand counts §4 fixes for them are what a
        // reader checks the golden's arithmetic against.
        Assert.Equal(4, expected.Distinct().Count());
        Assert.All(
            Lines().Where(line => line.EndsWith(" c", StringComparison.Ordinal)),
            line => Assert.Equal(7, line.Split(' ').Length));
    }

    [Fact]
    public void The_golden_carries_no_graphics_state_stack()
    {
        // This fixture's subject is the paint state; the stack is `PDF/clip-nesting`'s. Stated so
        // that a later edit which brought a `q` here has to decide which fixture it belongs to
        // rather than growing one into both.
        Assert.DoesNotContain("q", Lines());
        Assert.DoesNotContain("Q", Lines());
        Assert.Empty(Page().Ops.OfType<IrSaveOp>());
    }

    [Fact]
    public void The_input_paints_only_opaque_colours()
    {
        // FS-07 §4's `gs` prefix and §5's ExtGStates are F-PDF-alpha's subject, pinned by
        // `PDF/alpha-extgstate` — which paints a translucent fillPath, strokePath and line of its
        // own. A translucent paint here would add a `gs` line to this golden and move the fixture
        // onto that subject; one property per fixture is what keeps a red diagnosable.
        Assert.All(
            Page().Ops,
            op => Assert.Equal(
                0xFFu,
                op switch
                {
                    IrFillRectOp fill => fill.Rgba & 0xFFu,
                    IrFillPathOp fill => fill.Rgba & 0xFFu,
                    IrStrokePathOp stroke => stroke.Rgba & 0xFFu,
                    IrLineOp line => line.Rgba & 0xFFu,
                    _ => 0xFFu,
                }));
    }

    [Fact]
    public void The_input_is_the_page_its_readme_describes()
    {
        // The README's op table, in its order. The rasteriser's assertions and the veraPDF row will
        // be written against these ops, so they are pinned before those exist rather than after.
        Assert.Equal(432.0, Page().WidthPt);
        Assert.Equal(288.0, Page().HeightPt);

        Assert.Equal(
            [
                "fillRect", "strokePath", "strokePath", "strokePath", "line", "line",
                "fillPath", "fillPath",
            ],
            Page().Ops.Select(op => op.Op));

        // The three strokePaths differ only in cap, join, dash and colour: same five segments, one
        // row lower each time. That is what makes the raster comparison a comparison of the caps and
        // joins rather than of three unrelated shapes.
        List<IrStrokePathOp> strokes = [.. Page().Ops.OfType<IrStrokePathOp>()];
        Assert.All(strokes, stroke => Assert.Equal(6.0, stroke.WidthPt));
        Assert.All(strokes, stroke => Assert.Equal("MLLCL", new string([.. stroke.Path.Select(s => s.Cmd)])));
        Assert.Equal(
            [60.0, 60.0],
            [
                strokes[1].Path[0].Args[1] - strokes[0].Path[0].Args[1],
                strokes[2].Path[0].Args[1] - strokes[1].Path[0].Args[1],
            ]);
    }

    [Fact]
    public void The_input_is_a_valid_IR_document()
    {
        // EmitterFixtureInputTests already runs this over every discovered input.ir.json, including
        // this one. Repeated here because that suite is in another assembly: a reader debugging this
        // fixture should not have to know where else it is checked.
        IrValidationResult result = IrValidator.Validate(Document());

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    /// <summary>
    /// FS-07 §4's cap/join operand table, read out of the FS file: <c>cap:round</c> → <c>1</c>.
    /// </summary>
    /// <returns>The six rows, keyed <c>field:token</c>.</returns>
    private static Dictionary<string, string> CapJoinOperands()
    {
        Dictionary<string, string> table = [];

        foreach (string line in SpecFixtures.ReadRepositoryText("docs/FS/FS-07-pdf-png-output.md").Split('\n'))
        {
            Match row = CapJoinRow.Match(line.Trim());
            if (!row.Success)
            {
                continue;
            }

            // The operator letter has to match the field, or the table has been edited into saying
            // a cap is set by `j`, and every operand read out of it would then be in the wrong slot.
            string field = row.Groups["field"].Value;
            Assert.Equal(field == "cap" ? "J" : "j", row.Groups["op"].Value);

            table[field + ":" + row.Groups["token"].Value] = row.Groups["digit"].Value;
        }

        // The six rows FS-07 §4 states. Fewer means the table moved and this test is reading a
        // different part of the file — which would otherwise surface as a missing-key exception with
        // nothing pointing at the FS.
        Assert.Equal(6, table.Count);

        return table;
    }

    /// <summary>The FS-08 §3.1 JSON token for an enum value, which is its name lower-cased.</summary>
    /// <typeparam name="T">The enum.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The token.</returns>
    private static string Token<T>(T value)
        where T : struct, Enum =>
        value.ToString()!.ToLowerInvariant();

    /// <summary>One dash length as <see cref="PdfOperands.Coordinate"/> writes it.</summary>
    /// <param name="lengthPt">The length in points.</param>
    /// <returns>The operand.</returns>
    private static string Operand(double lengthPt) => PdfOperands.Coordinate(lengthPt);

    /// <summary>The vertices of a path built only from <c>M</c>, <c>L</c> and <c>Z</c>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The closed polygon's vertices, without repeating the first.</returns>
    private static (double X, double Y)[] Polygon(IReadOnlyList<IrPathSeg> path)
    {
        List<(double X, double Y)> points = [];

        foreach (IrPathSeg segment in path)
        {
            if (segment.Cmd is 'M' or 'L')
            {
                points.Add((segment.Args[0], segment.Args[1]));
            }
            else
            {
                Assert.Equal('Z', segment.Cmd);
            }
        }

        return [.. points];
    }

    /// <summary>The arithmetic mean of a polygon's vertices.</summary>
    /// <param name="polygon">The vertices.</param>
    /// <returns>The point.</returns>
    /// <remarks>
    /// For a regular pentagram this is the centre of the pentagon the two fill rules disagree about,
    /// which is the only point the assertion needs.
    /// </remarks>
    private static (double X, double Y) Centroid((double X, double Y)[] polygon) =>
        (polygon.Average(p => p.X), polygon.Average(p => p.Y));

    /// <summary>The nonzero winding number of a closed polygon about a point.</summary>
    /// <param name="point">The point.</param>
    /// <param name="polygon">The polygon's vertices, implicitly closed.</param>
    /// <returns>The signed number of times the polygon wraps the point.</returns>
    private static int Winding((double X, double Y) point, (double X, double Y)[] polygon)
    {
        int winding = 0;

        for (int i = 0; i < polygon.Length; i++)
        {
            (double X, double Y) a = polygon[i];
            (double X, double Y) b = polygon[(i + 1) % polygon.Length];

            if (a.Y <= point.Y)
            {
                if (b.Y > point.Y && Side(a, b, point) > 0.0)
                {
                    winding++;
                }
            }
            else if (b.Y <= point.Y && Side(a, b, point) < 0.0)
            {
                winding--;
            }
        }

        return winding;
    }

    /// <summary>How many polygon edges a ray from the point crosses — the even-odd count.</summary>
    /// <param name="point">The point.</param>
    /// <param name="polygon">The polygon's vertices, implicitly closed.</param>
    /// <returns>The crossing count.</returns>
    private static int Crossings((double X, double Y) point, (double X, double Y)[] polygon)
    {
        int crossings = 0;

        for (int i = 0; i < polygon.Length; i++)
        {
            (double X, double Y) a = polygon[i];
            (double X, double Y) b = polygon[(i + 1) % polygon.Length];

            if (a.Y > point.Y != b.Y > point.Y
                && point.X < (((b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y)) + a.X))
            {
                crossings++;
            }
        }

        return crossings;
    }

    /// <summary>Which side of the directed edge <c>a → b</c> a point lies on.</summary>
    /// <param name="a">The edge's start.</param>
    /// <param name="b">The edge's end.</param>
    /// <param name="point">The point.</param>
    /// <returns>Positive left, negative right, zero collinear.</returns>
    private static double Side((double X, double Y) a, (double X, double Y) b, (double X, double Y) point) =>
        ((b.X - a.X) * (point.Y - a.Y)) - ((point.X - a.X) * (b.Y - a.Y));

    /// <summary>Plays the fixture's input and returns the one page's operator text.</summary>
    /// <returns>The produced content stream.</returns>
    private static string Play()
    {
        DocumentIr document = Document();
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        IrPlayback.Play(document, emitter, Meta(), PdfProfile.Pdf17, new Dictionary<int, PdfFontPayload>());

        return emitter.SinglePage();
    }

    /// <summary>Plays the fixture's input and returns the bytes the seam handed back.</summary>
    /// <returns>The produced bytes.</returns>
    private static byte[] PlayBytes()
    {
        DocumentIr document = Document();
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(document));

        return IrPlayback.Play(
            document,
            emitter,
            Meta(),
            PdfProfile.Pdf17,
            new Dictionary<int, PdfFontPayload>());
    }

    /// <summary>The golden's lines, without the trailing empty one the final LF produces.</summary>
    /// <returns>One entry per operator sequence.</returns>
    private static string[] Lines() =>
        Encoding.UTF8.GetString(SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesGolden))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static DocumentIr Document() =>
        IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.DashStrokesInput));

    private static IrPage Page() => Assert.Single(Document().Pages);

    /// <summary>
    /// Metadata for the play. Every field is a constant: this fixture asserts nothing about §8 or
    /// §9, and a value derived from a clock or a digest here would make the test non-deterministic
    /// for no gain.
    /// </summary>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta Meta() => new(
        Title: null,
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);
}
