using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The middle link of FS-07 §7 row 5's "identical geometry": the raster spelling of a glyph outline
/// and the vector one are two sinks over <b>one</b> walk of one <c>glyf</c> record, and each is
/// faithful to that walk.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this class is on this side of the tree.</b> The two back-ends are siblings that must not
/// reference each other (FS-00 §4), and <c>tests/Rendlio.Render.Pdf.Tests</c> reaches nothing above
/// stage 6 on purpose — so no assembly can hold both an <c>SKPath</c> and the PDF emitter. This one
/// can hold the raster sink (<see cref="TrueTypeFace"/>, internal to the project it tests) and the
/// shared reader (<see cref="SfntGlyphOutlines"/>, public in <c>Rendlio.Ir</c>), which is the pair
/// the claim is about: the PDF side asserts its content stream equals
/// <c>SfntGlyphOutlines.Outline</c>, and this asserts that what the raster canvas fills is the same
/// walk.
/// </para>
/// <para>
/// <b>Against the walk, not against each other, and that is what makes it exact.</b> The two sinks
/// speak different vocabularies on purpose: Skia keeps TrueType's quadratics, because its scan
/// converter chooses an anti-aliaser by a path's point count and a re-spelled curve moves pixels
/// (FS-07 §11), while FS-08 §3.1's path language has no quadratic and raises each one to the exactly
/// equal cubic. Comparing the two spellings directly means re-deriving one from the other, and the
/// derivation runs on numbers neither sink holds — the raster one has already narrowed to
/// <see cref="float"/> — which is exact on Carlito's 2048-unit em and is not on Caladea's 1000
/// (measured 2026-11-17). So the walk is recorded once through the public
/// <see cref="IGlyphOutlineSink"/> and each sink is held against <em>it</em>: the same
/// <see cref="double"/>s, the same expressions, no tolerance anywhere.
/// </para>
/// <para>
/// <b>Over every glyph of every bundled face, not only gid 0.</b> Row 5 draws gid 0, but the
/// property is the reader's rather than that glyph's, and a divergence introduced in either sink
/// would be found on whichever glyph happened to exercise it. All twenty-six faces of FS-06 §2,
/// which is both ems FS-07 OPEN-14 measured and the five families ADR-018 added on top of them.
/// </para>
/// </remarks>
public sealed class SharedOutlineReaderTests
{
    /// <summary>The size the comparison runs at — FS-06 §5's default, and not Skia's canonical path size.</summary>
    private const double SizePt = 11.0;

    /// <summary>The provenance a test's own read carries; never a message a user sees.</summary>
    private const string TestProvenance = "Read by SharedOutlineReaderTests.";

    /// <summary>Two thirds, the degree-elevation coefficient — the same constant the IR sink uses.</summary>
    private const double TwoThirds = 2.0 / 3.0;

    [Theory]
    [MemberData(nameof(VendoredFaces.AllRows), MemberType = typeof(VendoredFaces))]
    public void Both_sinks_are_faithful_to_one_walk_of_one_record(string name)
    {
        VendoredFaces.Face face = VendoredFaces.Named(name);

        Assert.True(TrueTypeFace.TryRead(face.Bytes, out TrueTypeFace? raster), name + " declined by the raster reader");
        Assert.True(
            SfntGlyphOutlines.TryRead(face.Bytes, TestProvenance, out SfntGlyphOutlines? shared),
            name + " declined by the shared reader");

        Assert.Equal(raster!.GlyphCount, shared!.GlyphCount);
        Assert.Equal(raster.UnitsPerEm, shared.UnitsPerEm);

        List<string> differ = [];
        int drawn = 0;
        for (int gid = 0; gid < raster.GlyphCount; gid++)
        {
            Recorder walk = new();
            bool drew = shared.Walk((ushort)gid, SizePt, walk);

            using SKPath? skia = raster.Outline((ushort)gid, SizePt);
            IReadOnlyList<IrPathSeg>? segments = shared.Outline((ushort)gid, SizePt);

            if (!drew)
            {
                // A glyph the walk emitted nothing for draws nothing in either sink, and there is no
                // third state.
                if (skia is not null || segments is not null)
                {
                    differ.Add(FormattableString.Invariant($"gid {gid}: the walk drew nothing but a sink produced a path"));
                }

                continue;
            }

            drawn++;
            Assert.NotNull(skia);
            Assert.NotNull(segments);

            foreach (string disagreement in walk.Against(skia!, segments!))
            {
                differ.Add(FormattableString.Invariant($"gid {gid}: {disagreement}"));
            }
        }

        Assert.True(drawn > 0, name + " drew no glyph at all, so nothing was compared");
        Assert.Equal([], differ);
    }

    [Fact]
    public void Gid_0_is_drawn_by_both_sinks_on_every_face_whose_notdef_has_contours()
    {
        // FS-07 §7 row 5's own glyph, called out of the sweep above because the row's whole claim
        // rests on it: a face whose `.notdef` drew nothing would make the PDF side's geometry
        // assertions true and empty, and this is where that would be visible.
        //
        // Which faces those are is VendoredFaces.EmptyNotdef, and it is asserted here in BOTH
        // directions rather than used as a skip list — a face that quietly stopped drawing gid 0 is
        // exactly the defect this test exists to find, and one that started drawing it is a
        // re-vendoring that moved a document off FS-07 OPEN-19's W7004 branch. Eight of the
        // twenty-six ship an empty .notdef and all eight came with ADR-018.
        List<string> empty = [];
        foreach (VendoredFaces.Face face in VendoredFaces.All)
        {
            Assert.True(TrueTypeFace.TryRead(face.Bytes, out TrueTypeFace? raster), face.Name);
            Assert.True(
                SfntGlyphOutlines.TryRead(face.Bytes, TestProvenance, out SfntGlyphOutlines? shared),
                face.Name);

            using SKPath? skia = raster!.Outline(0, SizePt);
            IReadOnlyList<IrPathSeg>? segments = shared!.Outline(0, SizePt);

            // Whatever the record holds, the two sinks agree about it — that is row 5's "one
            // geometry" at the one glyph the row names, and it holds for all twenty-six.
            Assert.True(
                (skia is null) == (segments is null),
                $"{face.Name}: the raster sink {(skia is null ? "drew nothing" : "drew a path")} for gid 0 "
                + $"where the shared reader {(segments is null ? "drew nothing" : "drew a path")}.");

            if (segments is null)
            {
                empty.Add(face.Name);
                continue;
            }

            Assert.NotNull(skia);
            Assert.NotEmpty(segments);
        }

        Assert.Equal(VendoredFaces.EmptyNotdef.Order(StringComparer.Ordinal), empty.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_last_resort_faces_notdef_is_the_one_a_reader_sees_and_it_draws()
    {
        // FS-06 §6 step 7 draws a missing glyph as gid 0 of the LAST-RESORT font, and §1 step 6
        // makes that Carlito Regular — so of the twenty-six .notdef records, this is the only one a
        // reader of a Rendlio page meets through the missing-glyph route. Eight faces ship an empty
        // one (VendoredFaces.EmptyNotdef) and a bundle that put the last resort among them would
        // turn every W5004 placeholder invisible while the report went on counting them. Asserted
        // on its own, beside the census, because the census alone would pass just as happily if
        // this face joined it.
        VendoredFaces.Face face = VendoredFaces.LastResort;
        Assert.False(face.NotdefIsEmpty, face.Name);

        Assert.True(TrueTypeFace.TryRead(face.Bytes, out TrueTypeFace? raster));
        Assert.True(SfntGlyphOutlines.TryRead(face.Bytes, TestProvenance, out SfntGlyphOutlines? shared));

        using SKPath? skia = raster!.Outline(0, SizePt);
        IReadOnlyList<IrPathSeg>? segments = shared!.Outline(0, SizePt);

        Assert.NotNull(skia);
        Assert.NotNull(segments);
        Assert.NotEmpty(segments);
    }

    /// <summary>
    /// One walk's segments as the walk itself spelled them — the <see cref="double"/>s both sinks
    /// were handed, before either narrowed or elevated anything.
    /// </summary>
    private sealed class Recorder : IGlyphOutlineSink
    {
        private readonly List<(char Verb, double[] Args)> _segments = [];

        /// <inheritdoc/>
        public void MoveTo(double x, double y) => _segments.Add(('M', [x, y]));

        /// <inheritdoc/>
        public void LineTo(double x, double y) => _segments.Add(('L', [x, y]));

        /// <inheritdoc/>
        public void QuadTo(double controlX, double controlY, double x, double y) =>
            _segments.Add(('Q', [controlX, controlY, x, y]));

        /// <inheritdoc/>
        public void CubicTo(double control1X, double control1Y, double control2X, double control2Y, double x, double y) =>
            _segments.Add(('C', [control1X, control1Y, control2X, control2Y, x, y]));

        public void Close() => _segments.Add(('Z', []));

        /// <summary>Holds both sinks to this walk.</summary>
        /// <param name="skia">The raster sink's path.</param>
        /// <param name="segments">The IR sink's segments.</param>
        /// <returns>One description per disagreement; empty when both are faithful.</returns>
        internal IEnumerable<string> Against(SKPath skia, IReadOnlyList<IrPathSeg> segments)
        {
            foreach (string disagreement in AgainstSkia(skia))
            {
                yield return disagreement;
            }

            foreach (string disagreement in AgainstIr(segments))
            {
                yield return disagreement;
            }
        }

        /// <summary>
        /// The raster sink narrows each coordinate to <see cref="float"/> once and changes nothing
        /// else: the same verbs, in the same order, at the same points.
        /// </summary>
        /// <param name="skia">The path.</param>
        /// <returns>One description per disagreement.</returns>
        private IEnumerable<string> AgainstSkia(SKPath skia)
        {
            var points = new SKPoint[4];
            int index = 0;

            using SKPath.RawIterator walk = skia.CreateRawIterator();
            while (true)
            {
                SKPathVerb verb = walk.Next(points);
                if (verb == SKPathVerb.Done)
                {
                    if (index != _segments.Count)
                    {
                        yield return FormattableString.Invariant(
                            $"the raster sink has {index} segments where the walk emitted {_segments.Count}");
                    }

                    yield break;
                }

                if (index >= _segments.Count)
                {
                    yield return FormattableString.Invariant(
                        $"the raster sink has more than the walk's {_segments.Count} segments");
                    yield break;
                }

                (char expected, double[] args) = _segments[index++];
                bool same = verb switch
                {
                    SKPathVerb.Move => expected == 'M' && At(args, 0, points[0]),
                    SKPathVerb.Line => expected == 'L' && At(args, 0, points[1]),
                    SKPathVerb.Quad => expected == 'Q' && At(args, 0, points[1]) && At(args, 2, points[2]),
                    SKPathVerb.Close => expected == 'Z',
                    _ => false,
                };

                if (!same)
                {
                    yield return FormattableString.Invariant(
                        $"the raster sink spells segment {index - 1} as {verb} where the walk emitted {expected} ({Spell(args)})");
                    yield break;
                }
            }
        }

        /// <summary>
        /// The IR sink keeps every coordinate and raises each quadratic to the cubic FS-08 §3.1
        /// admits — computed here from the walk's own operands, in the same order, so the
        /// comparison is exact rather than a tolerance.
        /// </summary>
        /// <param name="segments">The IR sink's segments.</param>
        /// <returns>One description per disagreement.</returns>
        private IEnumerable<string> AgainstIr(IReadOnlyList<IrPathSeg> segments)
        {
            if (segments.Count != _segments.Count)
            {
                yield return FormattableString.Invariant(
                    $"the IR sink has {segments.Count} segments where the walk emitted {_segments.Count}");
                yield break;
            }

            double x = 0.0, y = 0.0;
            for (int index = 0; index < segments.Count; index++)
            {
                (char verb, double[] args) = _segments[index];
                IrPathSeg segment = segments[index];

                double[] expected = verb switch
                {
                    'M' or 'L' => args,
                    'Q' =>
                    [
                        x + (TwoThirds * (args[0] - x)),
                        y + (TwoThirds * (args[1] - y)),
                        args[2] + (TwoThirds * (args[0] - args[2])),
                        args[3] + (TwoThirds * (args[1] - args[3])),
                        args[2],
                        args[3],
                    ],
                    _ => [],
                };

                char command = verb == 'Q' ? 'C' : verb;
                if (segment.Cmd != command || !segment.Args.SequenceEqual(expected))
                {
                    yield return FormattableString.Invariant(
                        $"the IR sink spells segment {index} as {segment.Cmd} ({Spell(segment.Args)}) where the walk gives {command} ({Spell(expected)})");
                    yield break;
                }

                if (verb is 'M' or 'L')
                {
                    (x, y) = (args[0], args[1]);
                }
                else if (verb == 'Q')
                {
                    (x, y) = (args[2], args[3]);
                }
            }
        }

        /// <summary>Whether a recorded point, narrowed once, is the point the raster sink holds.</summary>
        /// <param name="args">The recorded arguments.</param>
        /// <param name="offset">The index of the point's x within them.</param>
        /// <param name="point">The raster sink's point.</param>
        /// <returns><see langword="true"/> when they are the same coordinate.</returns>
        private static bool At(double[] args, int offset, SKPoint point) =>
            args.Length > offset + 1 && (float)args[offset] == point.X && (float)args[offset + 1] == point.Y;

        /// <summary>A segment's arguments, round-trippably.</summary>
        /// <param name="args">The arguments.</param>
        /// <returns>The text.</returns>
        private static string Spell(IReadOnlyList<double> args) =>
            string.Join(", ", args.Select(static value => value.ToString("R", CultureInfo.InvariantCulture)));
    }
}
