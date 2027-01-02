using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §2.3 rule 8 and §12, as a census over this front's own sources: no file that computes a
/// shape's geometry may name a <see cref="Math"/> trigonometric function, because
/// <see cref="DegreeTrig"/> is the one source FS-19 admits and <c>libm</c> differs across
/// platforms.
/// </summary>
/// <remarks>
/// <para>
/// <b>A census rather than an analyzer rule.</b> RENDLIO001/002 catch the network and the clock
/// (FS-00 §3 R4) and say nothing about <c>Math.Sin</c> — which is correct, because most of the
/// engine has no determinism claim about a transcendental and FS-06's shaping calls into HarfBuzz
/// anyway. What FS-19 §2.3 rule 8 states is narrower: <em>a preset's outline</em> must not depend
/// on the C runtime. So the scope is this front's files, named, and the rule is read off their
/// text.
/// </para>
/// <para>
/// <b>The scope is a name list and not the tree</b>, deliberately: a sweep of
/// <c>src/Rendlio.Layout</c> would either report FS-03's own files or have to carry an exception
/// list, and an exception list is where a new file quietly lands. A file added to this front is
/// added to <see cref="GeometryFiles"/> in the same change — and the count below is what makes
/// forgetting visible.
/// </para>
/// </remarks>
public sealed class ShapeGeometryCensusTests
{
    /// <summary>
    /// The files that compute a shape's geometry — FS-19 §2's own surface, plus the trig it rests
    /// on, the three RE-1162 phase 4a added to draw with it, the two RE-1162 phase 4b added to band a
    /// gradient fill, and the two phase 5 added to turn a text body with it.
    /// </summary>
    /// <remarks>
    /// The painter is in scope rather than exempt. It computes no guide, but it places an outline on
    /// a page, sizes a line end off a tangent and composes a group's transforms — every one of which
    /// is an angle's worth of arithmetic away from rule 8, and none of which may reach <c>libm</c>
    /// for it. Listing them costs nothing while they are clean and is what makes a later
    /// <c>Math.Cos</c> in one of them a red test rather than a platform difference in a golden.
    /// <c>GradientBands</c> turns <c>a:lin/@ang</c> into a direction, which is rule 8's case
    /// exactly, and <c>PolygonClip</c> cuts the outline those bands are drawn with. The text body's
    /// two are in for the same reason: §7.5 turns a body through <c>ShapeTransform.Rotate</c>, and
    /// its glyph outlines land on the page at whatever the cosine of that turn is.
    /// </remarks>
    private static readonly string[] GeometryFiles =
    [
        "src/Rendlio.Layout/ArrowheadGeometry.cs",
        "src/Rendlio.Layout/BevelProfiles.cs",
        "src/Rendlio.Layout/BezierFlattening.Subpaths.cs",
        "src/Rendlio.Layout/BezierFlattening.cs",
        "src/Rendlio.Layout/CompoundStroke.cs",
        "src/Rendlio.Layout/CustomGeometry.cs",
        "src/Rendlio.Layout/DegreeTrig.cs",
        "src/Rendlio.Layout/EdgeDistances.cs",
        "src/Rendlio.Layout/FaceLighting.cs",
        "src/Rendlio.Layout/GeometryGuideEvaluator.cs",
        "src/Rendlio.Layout/GeometryRefusal.cs",
        "src/Rendlio.Layout/GradientBands.cs",
        "src/Rendlio.Layout/GradientWay.cs",
        "src/Rendlio.Layout/InkCanvas.cs",
        "src/Rendlio.Layout/InkOutline.cs",
        "src/Rendlio.Layout/InkSource.cs",
        "src/Rendlio.Layout/LightRigs.cs",
        "src/Rendlio.Layout/PathBounds.cs",
        "src/Rendlio.Layout/PathTransform.cs",
        "src/Rendlio.Layout/PolygonClip.cs",
        "src/Rendlio.Layout/PresetGeometryAsset.cs",
        "src/Rendlio.Layout/PresetGeometryTable.cs",
        "src/Rendlio.Layout/ShapeFrameFills.cs",
        "src/Rendlio.Layout/ShapeFrameLetters.cs",
        "src/Rendlio.Layout/ShapeFrameLooks.cs",
        "src/Rendlio.Layout/ShapeFramePaint.cs",
        "src/Rendlio.Layout/ShapeFramePainter.cs",
        "src/Rendlio.Layout/ShapeFrameRelief.cs",
        "src/Rendlio.Layout/ShapeOutline.cs",
        "src/Rendlio.Layout/ShapeStyleTables.cs",
        "src/Rendlio.Layout/ShapeTextColumns.cs",
        "src/Rendlio.Layout/ShapeTextLayout.cs",
        "src/Rendlio.Layout/ShapeTextLetters.cs",
        "src/Rendlio.Layout/ShapeTextRules.cs",
        "src/Rendlio.Layout/ShapeTransform.cs",
        "src/Rendlio.Layout/TextEnvelope.cs",
        "src/Rendlio.Layout/TextWarps.cs",
        "src/Rendlio.Layout/WarpPath.cs",
    ];

    /// <summary>
    /// The <see cref="Math"/> members FS-19 §2.3 rule 8 rules out: every transcendental whose
    /// implementation is the C runtime's and therefore free to differ in the last place.
    /// </summary>
    /// <remarks>
    /// <c>Math.Sqrt</c> is deliberately absent — IEEE-754 requires square root to be correctly
    /// rounded, so it is platform-identical in the way the rest are not, and FS-19's own rule and
    /// <c>DegreeTrig</c>'s remarks both say so. <c>Math.Pow</c> is on the list because
    /// <c>pow(x, 0.5)</c> is not required to agree with <c>sqrt(x)</c>.
    /// </remarks>
    private static readonly string[] Forbidden =
    [
        "Math.Sin", "Math.Cos", "Math.Tan", "Math.Asin", "Math.Acos", "Math.Atan", "Math.Atan2",
        "Math.Pow", "Math.Exp", "Math.Log", "Math.Log2", "Math.Log10", "Math.Cbrt", "Math.SinCos",
        "Math.Sinh", "Math.Cosh", "Math.Tanh", "MathF.",
    ];

    [Fact]
    public void No_file_in_this_front_names_a_platform_dependent_transcendental()
    {
        List<string> findings = [];

        foreach (string file in GeometryFiles)
        {
            string source = RepoPaths.Text(file);
            foreach (string name in Forbidden)
            {
                // Outside a comment or a doc block, because both of them name these functions on
                // purpose: DegreeTrig's remarks explain why Math.Sin is refused, and a census that
                // could not tell the explanation from a call would forbid the explanation.
                foreach (string line in Code(source))
                {
                    if (line.Contains(name, StringComparison.Ordinal))
                    {
                        findings.Add($"{file}: {name} in `{line.Trim()}`");
                    }
                }
            }
        }

        findings.ShouldBeEmpty(
            "FS-19 §2.3 rule 8: all angle arithmetic goes through Rendlio.Layout.DegreeTrig — libm "
            + "differs across platforms and a preset's outline must not");
    }

    [Fact]
    public void The_census_scope_is_every_file_this_front_added_and_it_is_checked_by_count()
    {
        // The census's own blind spot, closed: its scope is the name list above, so a file this
        // front added and did not list would be swept by nothing. The count is read off disk rather
        // than restated, and every listed file has to exist.
        foreach (string file in GeometryFiles)
        {
            File.Exists(RepoPaths.File(file)).ShouldBeTrue(file);
        }

        // Every Rendlio.Layout source whose name marks it as this front's. A file called
        // `…Geometry…`, `Shape…`, `Path…`, `Bezier…`, `Arrowhead…`, `Preset…`, `Gradient…`, `Ink…`,
        // `PolygonClip…`, or one named for a light, a bevel, a line of several strips or a warp is one of ours by construction, and FS-03's own files (Cf*, Sheet*, Page*,
        // Grid*, Border*, …) are not — `Gradient` is not a prefix of `Grid`.
        string[] discovered =
        [
            .. Directory.EnumerateFiles(RepoPaths.File("src/Rendlio.Layout"), "*.cs")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(static name =>
                    name.Contains("Geometry", StringComparison.Ordinal)
                    || name.StartsWith("Shape", StringComparison.Ordinal)
                    || name.StartsWith("Bezier", StringComparison.Ordinal)
                    || name.StartsWith("Arrowhead", StringComparison.Ordinal)
                    || name.StartsWith("PathTransform", StringComparison.Ordinal)
                    || name.StartsWith("PathBounds", StringComparison.Ordinal)
                    || name.StartsWith("Preset", StringComparison.Ordinal)
                    || name.StartsWith("DegreeTrig", StringComparison.Ordinal)
                    || name.StartsWith("Gradient", StringComparison.Ordinal)
                    || name.StartsWith("Ink", StringComparison.Ordinal)
                    || name.StartsWith("PolygonClip", StringComparison.Ordinal)
                    || name.StartsWith("Bevel", StringComparison.Ordinal)
                    || name.StartsWith("CompoundStroke", StringComparison.Ordinal)
                    || name.StartsWith("EdgeDistances", StringComparison.Ordinal)
                    || name.StartsWith("FaceLighting", StringComparison.Ordinal)
                    || name.StartsWith("Light", StringComparison.Ordinal)
                    || name.StartsWith("TextEnvelope", StringComparison.Ordinal)
                    || name.Contains("Warp", StringComparison.Ordinal))
                .Select(static name => "src/Rendlio.Layout/" + name),
        ];

        // Four files match the predicate and are another front's rather than FS-19 §2's. Named one
        // by one rather than pattern-excluded, so a fifth has to be argued for in this list instead
        // of matching a loosened predicate — the list is the place the argument goes.
        //
        //   ShapeWarnings      — RE-1228's W42xx table. Registers codes; computes no geometry.
        //   AnchorGeometry     — FS-03 §14's anchor → rectangle maths, which this front is stated
        //                        on top of (FS-19 §3) and does not touch.
        //   ContentGeometry    — FS-03 §8's cell-content boxes. "Geometry" in the FS-03 sense.
        //   ShapeLines         — how high a line of text is in each font (FS-19 §7.6): a table, no outline.
        //   SvgWalkerGeometry  — FS-01 §2.1.1's SVG basic shapes (RE-1238). It builds paths, but
        //                        from an `svg` element's own attributes, not from a preset
        //                        definition and not through a guide: no §2.3 formula reaches it and
        //                        no angle of its own is computed, so rule 8 has nothing to say
        //                        about it. FS-01 owns whether it needs a determinism claim.
        //
        // These files are outside rule 8's scope on purpose: the rule is about a
        // preset's outline, and none of them computes one. Whether the two FS-03 ones should route
        // through DegreeTrig is FS-03's question and FS-03 §8.6 already answers it for the one that
        // needs an angle.
        string[] notGeometry =
        [
            "src/Rendlio.Layout/AnchorGeometry.cs",
            "src/Rendlio.Layout/ContentGeometry.cs",
            "src/Rendlio.Layout/ShapeLines.cs",
            "src/Rendlio.Layout/ShapeWarnings.cs",
            "src/Rendlio.Layout/SvgWalkerGeometry.cs",
        ];

        discovered.Except(notGeometry).Order(StringComparer.Ordinal).ShouldBe(
            GeometryFiles.Order(StringComparer.Ordinal),
            Case.Sensitive,
            "a file added to FS-19 §2's geometry front is added to GeometryFiles in the same change");
    }

    /// <summary>
    /// A source's lines with its comments and doc blocks removed — crude on purpose, because the
    /// only thing it has to get right is that a name inside <c>//</c> or <c>///</c> is prose.
    /// </summary>
    /// <remarks>
    /// No string-literal handling, and none is needed: a Rendlio source that carried
    /// <c>"Math.Sin"</c> in a message would be naming the thing it refuses, which is exactly what
    /// the doc blocks do — and if one ever does, the census reporting it is the conservative
    /// direction.
    /// </remarks>
    private static IEnumerable<string> Code(string source)
    {
        bool inBlock = false;
        foreach (string raw in source.Split('\n'))
        {
            string line = raw;

            if (inBlock)
            {
                int end = line.IndexOf("*/", StringComparison.Ordinal);
                if (end < 0)
                {
                    continue;
                }

                line = line[(end + 2)..];
                inBlock = false;
            }

            int start = line.IndexOf("/*", StringComparison.Ordinal);
            if (start >= 0)
            {
                inBlock = true;
                line = line[..start];
            }

            int slashes = line.IndexOf("//", StringComparison.Ordinal);
            if (slashes >= 0)
            {
                line = line[..slashes];
            }

            if (!string.IsNullOrWhiteSpace(line))
            {
                yield return line;
            }
        }
    }

    [Fact]
    public void The_comment_stripper_does_not_hide_a_real_call()
    {
        // The census's own falsifier. Its scope is code lines, so a stripper that returned nothing
        // would make every assertion above vacuous — and one that stripped too little would forbid
        // DegreeTrig's own remarks. Both directions, on a probe rather than on the tree.
        const string probe = """
            /// <remarks>Math.Sin is refused here.</remarks>
            double a = Math.Cos(x);   // and Math.Tan in a trailing comment
            /* Math.Atan2 in a block
               Math.Exp still in it */
            double b = Math.Pow(y, 2);
            """;

        string[] code = [.. Code(probe)];

        string joined = string.Join("\n", code);
        joined.ShouldContain("Math.Cos", Case.Sensitive, "a real call survives");
        joined.ShouldContain("Math.Pow", Case.Sensitive, "a call after a block comment survives");
        joined.ShouldNotContain("Math.Sin", Case.Sensitive, "a doc line is prose");
        joined.ShouldNotContain("Math.Tan", Case.Sensitive, "a trailing comment is prose");
        joined.ShouldNotContain("Math.Atan2", Case.Sensitive, "a block comment is prose");
        joined.ShouldNotContain("Math.Exp", Case.Sensitive, "and its continuation lines too");
    }

    [Fact]
    public void DegreeTrig_is_reached_by_every_operator_FS_19_2_3_names_as_trigonometric()
    {
        // The positive half of rule 8: the six operators that take an angle have to route through
        // DegreeTrig, and a census of absences cannot see one that quietly returned a constant.
        string source = RepoPaths.Text("src/Rendlio.Layout/GeometryGuideEvaluator.cs");

        foreach (string call in (string[])
            ["DegreeTrig.Sin", "DegreeTrig.Cos", "DegreeTrig.Tan", "DegreeTrig.Atan2"])
        {
            source.ShouldContain(call, Case.Sensitive);
        }

        // And every one of the six operators is evaluated, not silently defaulted: each has a case
        // label in the switch.
        foreach (string op in (string[])["at2", "cat2", "cos", "sat2", "sin", "tan"])
        {
            Regex.IsMatch(source, "case \"" + Regex.Escape(op) + "\":", RegexOptions.None)
                .ShouldBeTrue(op);
        }
    }
}
