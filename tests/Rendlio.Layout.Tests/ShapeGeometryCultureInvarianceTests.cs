using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §2's geometry front under a hostile ambient culture — the one input a library never gets to
/// choose (FS-00 §3 R4).
/// </summary>
/// <remarks>
/// <para>
/// <b>The hook is the literal, and the front has exactly one place that reads one.</b> Every number
/// a definition states arrives as the <em>text</em> the source wrote: <c>ST_AdjCoordinate</c> is a
/// union of a number and a guide name, so <see cref="GeometryGuideEvaluator"/> looks a token up and,
/// failing that, parses it. That parse is the single site in this front where
/// <see cref="CultureInfo.CurrentCulture"/> could be read, and reading it would not merely shift a
/// decimal point: the parse admits no group separator, so under <c>de-DE</c> or <c>tr-TR</c> — where
/// <c>.</c> is one — <c>"1.0"</c> would stop parsing altogether and the shape that states it would
/// <em>refuse</em>. A blank shape and a W4210, on a sheet that draws correctly on the author's
/// machine, is the <c>docs/DEVELOPMENT.md</c> §6 shape exactly.
/// </para>
/// <para>
/// <b>Which test carries that claim is measured here rather than assumed.</b> Walking the whole
/// preset table under a foreign culture is the obvious cover and it is <em>not</em> the falsifier:
/// swapping the evaluator's <see cref="CultureInfo.InvariantCulture"/> for the current one leaves
/// every one of the 121 presets drawing the same outline, because — as
/// <see cref="No_literal_in_the_committed_table_is_one_a_foreign_culture_reads_differently"/>
/// measures — not one literal in the committed asset carries a decimal point. So the table walk is
/// kept for breadth, its blind spot is pinned in its own units next to it, and
/// <see cref="A_decimal_literal_is_one_and_a_half_under_a_real_foreign_culture"/> is what actually
/// separates the two parses. If a re-transcription ever states a fractional literal, that census
/// reddens and the table walk becomes a second falsifier for free.
/// </para>
/// <para>
/// <b>The parse is walked as well as the evaluation.</b> <see cref="PresetGeometryTable.Asset"/> is
/// lazy and cached, so whichever test touches it first fixes the culture its <em>read</em> ran
/// under — a suite that only re-evaluated the cached definitions would say nothing about that read.
/// The theory below therefore re-parses the committed bytes inside the foreign culture and compares
/// that table's outlines to the invariant one's, which covers the reader and the evaluator in one
/// measurement.
/// </para>
/// <para>
/// Real cultures rather than a hand-built <see cref="NumberFormatInfo"/>, for the reason
/// <see cref="PageSetupCultureInvarianceTests"/> gives: the ICU build on the Linux runner is not this
/// box's. Each run asserts that setting the culture did something, so a tree that opted back in to
/// <c>InvariantGlobalization</c> could not pass these vacuously.
/// </para>
/// </remarks>
public sealed class ShapeGeometryCultureInvarianceTests
{
    /// <summary>The box every preset is evaluated at — asymmetric, so <c>ss</c> and <c>ls</c> differ.</summary>
    private const double BoxWidth = 100.0;

    /// <summary>The box's height.</summary>
    private const double BoxHeight = 50.0;

    /// <summary>The cultures every theory here runs under, and the census measures against.</summary>
    private static readonly string[] Cultures = ["tr-TR", "de-DE", "el-GR"];

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_committed_asset_reparsed_under_a_real_foreign_culture_draws_the_same_table(string culture)
    {
        // Breadth: the reader over the committed bytes, then every guide formula, every path
        // argument and every a:rect edge of the whole table, under the foreign culture — against the
        // table this process parsed and walked under the invariant one.
        string invariant = Describe(PresetGeometryTable.Asset);
        string foreign = InCulture(
            culture,
            static () => Describe(PresetGeometryAsset.Parse(
                PresetGeometryTable.ReadResource(),
                PresetGeometryTable.SourcePath)));

        foreign.ShouldBe(invariant, culture);
    }

    [Fact]
    public void No_literal_in_the_committed_table_is_one_a_foreign_culture_reads_differently()
    {
        // The blind spot of the theory above, in its own units. Every token in the asset that is a
        // number rather than a guide name, parsed the way the evaluator parses it and then again
        // under each foreign culture: a token the two readings disagree about is one the table walk
        // would catch, and there are none. Measured rather than argued, because "the attachment
        // writes its coordinates as integers" is a property of a 4 947-line transcription that no
        // one would notice losing.
        List<string> separating = [];

        foreach (string token in LiteralTokens(PresetGeometryTable.Asset))
        {
            double invariant = double.Parse(
                token,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture);

            foreach (string culture in Cultures)
            {
                bool read = double.TryParse(
                    token,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    new CultureInfo(culture),
                    out double foreign);

                if (!read || !foreign.Equals(invariant))
                {
                    separating.Add($"{token} ({culture})");
                }
            }
        }

        separating.ShouldBeEmpty(
            "every literal in spec/drawing/preset-geometries.json is an integer, so walking the "
            + "table under a foreign culture cannot separate an invariant parse from a "
            + "culture-sensitive one — A_decimal_literal_is_one_and_a_half_under_a_real_foreign_"
            + "culture is the row that does. A non-empty list here is not a defect: it means the "
            + "table walk has become a falsifier too, and this assertion is what should then be "
            + "inverted.");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void A_decimal_literal_is_one_and_a_half_under_a_real_foreign_culture(string culture)
    {
        // The falsifier, in §20.1.10.76's own spelling ("*/ w 1.0 2.0"): ST_AdjCoordinate's union
        // admits a decimal literal whether or not the committed table happens to state one, and a
        // custGeom is producer output. Measured: with the evaluator's parse switched to the current
        // culture this row fails in all three cultures — 'val 1.5' refusing with "references the
        // undefined guide '1.5'" — while the table walk above stays green.
        PresetGeometryDefinition decimals = CustomGeometry.ToDefinition(
            [],
            [
                new GeometryGuide("a", "val 1.5"),
                new GeometryGuide("b", "*/ 100 1.0 8.0"),
                new GeometryGuide("c", "val -0.25"),
            ],
            null,
            [
                new GeometryPath(0, 0, GeometryPathFill.Norm, Stroke: true, ExtrusionOk: false,
                [
                    new GeometryPathCommand(GeometryCommand.MoveTo, ["a", "b"]),
                    new GeometryPathCommand(GeometryCommand.LnTo, ["c", "2.5"]),
                    new GeometryPathCommand(GeometryCommand.Close, []),
                ]),
            ])
            with
        {
            // In points, so that the literals come out as they are written.
            UnitsPerPoint = 1.0,
        };

        ImmutableArray<ShapeSubpath> outline = InCulture(culture, () =>
        {
            ShapeOutline.TryBuild(decimals, BoxWidth, BoxHeight, null, out ImmutableArray<ShapeSubpath> built, out GeometryRefusal? refusal)
                .ShouldBeTrue($"{culture}: {refusal?.Kind} {refusal?.Detail}");
            return built;
        });

        // The values, not merely the drawing: a parse that read "1.5" as fifteen would still draw.
        outline.Length.ShouldBe(1);
        outline[0].Segments[0].Args[0].ShouldBe(1.5, culture);
        outline[0].Segments[0].Args[1].ShouldBe(12.5, culture);
        outline[0].Segments[1].Args[0].ShouldBe(-0.25, culture);
        outline[0].Segments[1].Args[1].ShouldBe(2.5, culture);
    }

    /// <summary>
    /// Every token in a table that is a number rather than a guide name — the operands of each
    /// <c>@fmla</c>, each path command's arguments and each <c>a:rect</c> edge.
    /// </summary>
    /// <param name="asset">The table to walk.</param>
    /// <returns>The literal tokens, with duplicates, in document order.</returns>
    private static IEnumerable<string> LiteralTokens(PresetGeometryAsset asset)
    {
        foreach (PresetGeometryDefinition definition in asset.Presets)
        {
            foreach (GeometryGuide guide in definition.AdjustValues.Concat(definition.Guides))
            {
                // The operator is parts[0] and is never a number; its operands are what may be one.
                foreach (string token in guide.Formula.Split(
                    (char[])[' ', '\t', '\r', '\n'],
                    StringSplitOptions.RemoveEmptyEntries).Skip(1))
                {
                    if (IsLiteral(token))
                    {
                        yield return token;
                    }
                }
            }

            if (definition.TextRect is GeometryTextRect rect)
            {
                foreach (string token in (string[])[rect.Left, rect.Top, rect.Right, rect.Bottom])
                {
                    if (IsLiteral(token))
                    {
                        yield return token;
                    }
                }
            }

            foreach (GeometryPath path in definition.Paths)
            {
                foreach (GeometryPathCommand command in path.Commands)
                {
                    foreach (string token in command.Args)
                    {
                        if (IsLiteral(token))
                        {
                            yield return token;
                        }
                    }
                }
            }
        }
    }

    /// <summary>Whether a token is a number under the reading the evaluator gives one.</summary>
    private static bool IsLiteral(string token) => double.TryParse(
        token,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture,
        out _);

    /// <summary>
    /// A whole preset table's geometry as text: every subpath's fill mode, stroke flag and segment,
    /// and the text rectangle beside it.
    /// </summary>
    /// <param name="asset">The table to walk.</param>
    /// <returns>One line per preset, in the asset's own order.</returns>
    /// <remarks>
    /// Written with an explicit invariant format throughout, so the description itself can never be
    /// the thing that varies — the same precaution, for the same reason, as
    /// <see cref="CfPageTests"/>'s. <c>a:rect</c> is walked as well as
    /// <c>pathLst</c> because §20.1.9.22's four edges are guide expressions no path walk reaches, so
    /// a literal only a rectangle states would be outside everything else here.
    /// </remarks>
    private static string Describe(PresetGeometryAsset asset)
    {
        var text = new StringBuilder();

        foreach (PresetGeometryDefinition definition in asset.Presets)
        {
            text.Append(definition.Name);

            ShapeOutline.TryBuild(
                definition,
                BoxWidth,
                BoxHeight,
                null,
                out ImmutableArray<ShapeSubpath> outline,
                out GeometryRefusal? refusal)
                .ShouldBeTrue($"{definition.Name}: {refusal?.Detail}");

            foreach (ShapeSubpath subpath in outline)
            {
                text.Append(FormattableString.Invariant($"|{subpath.Fill}/{subpath.Stroke}:"));
                foreach (IrPathSeg segment in subpath.Segments)
                {
                    text.Append(' ').Append(segment.Cmd);
                    foreach (double argument in segment.Args)
                    {
                        text.Append(' ').Append(argument.ToString("R", CultureInfo.InvariantCulture));
                    }
                }
            }

            if (ShapeOutline.TryTextRect(definition, BoxWidth, BoxHeight, null, out IrRect rect, out _))
            {
                text.Append("|rect")
                    .Append(' ').Append(rect.X.ToString("R", CultureInfo.InvariantCulture))
                    .Append(' ').Append(rect.Y.ToString("R", CultureInfo.InvariantCulture))
                    .Append(' ').Append(rect.W.ToString("R", CultureInfo.InvariantCulture))
                    .Append(' ').Append(rect.H.ToString("R", CultureInfo.InvariantCulture));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Runs <paramref name="body"/> with <paramref name="culture"/> current, then restores what was
    /// there. <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so
    /// a concurrently running test collection is unaffected.
    /// </summary>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Under InvariantGlobalization setting the culture does nothing at all, and a test that
            // then compares two identical runs passes forever. None of the three separates fractions
            // with a dot.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldNotBe("1.5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
