using System.Text.RegularExpressions;

namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// FS-16 §9's cardinality claim, checked against the registry it names: "Cardinality is bounded:
/// <c>feature_id</c> by the registry (spec/features.yaml)".
/// </summary>
/// <remarks>
/// <para><b>The registry is READ, never written.</b> <c>spec/</c> is M1-exclusive
/// (apps/README.md rule 1) and this lane holds no opinion about what belongs in it — what these rows
/// check is that the pattern this recorder admits accepts every id the registry already holds, and
/// that it is the same pattern the compat-report schema declares.</para>
/// <para><b>Why the id shape matters here at all.</b> The <c>feature_id</c> label is the only §9
/// dimension whose values are neither a closed enumeration nor a fixed-width code, so it is the one
/// that could become unbounded. The engine's own generator polices the registry file; this polices
/// the recorder against it, from the other side of the CLI seam and without linking any engine code.</para>
/// </remarks>
public sealed partial class FeatureRegistryShapeTests
{
    [Fact]
    public void Every_registry_id_is_one_this_recorder_will_publish()
    {
        // The direction that matters. An id the registry holds and this recorder drops is a feature
        // missing from the URS §9.5 fidelity board with nothing anywhere to say why — the board would
        // simply never show it, and a missing series looks like a feature nobody used.
        IReadOnlyList<string> ids = RegistryIds();

        ids.Count.ShouldBeGreaterThan(100, "the registry parse found almost nothing — it moved");

        string[] refused = [.. ids.Where(id => !PlaygroundLabelValues.IsFeatureId(id))];
        refused.ShouldBeEmpty(
            "these spec/features.yaml ids would be dropped rather than published: the pattern in "
            + "PlaygroundLabelValues no longer matches the registry it is supposed to bound");
    }

    [Fact]
    public void Every_registry_id_fits_inside_the_label_length_bound()
    {
        // The cheap guard in front of the pattern. It exists to reject a very long string before the
        // regex runs, and a bound below the longest real id would silently drop the longest features.
        IReadOnlyList<string> ids = RegistryIds();

        string longest = ids.OrderByDescending(id => id.Length).First();
        longest.Length.ShouldBeLessThanOrEqualTo(PlaygroundLabelValues.MaxLabelLength);
    }

    [Fact]
    public void The_registry_is_well_inside_the_distinct_id_ceiling()
    {
        // The ceiling is not the registry's size, and it must not be: it is the point at which a
        // recorder stops trusting what it is handed. Held some way above the registry so a normal
        // milestone of new features cannot reach it, and far enough below a cardinality problem to
        // still be a bound.
        IReadOnlyList<string> ids = RegistryIds();

        ids.Count.ShouldBeLessThan(
            PlaygroundLabelValues.MaxDistinctFeatureIds,
            "the feature registry has grown past the recorder's distinct-id ceiling: raise "
            + "MaxDistinctFeatureIds deliberately rather than letting ids be dropped");
    }

    [Fact]
    public void A_value_that_is_id_shaped_but_endless_is_still_bounded()
    {
        // What the ceiling is FOR. A CLI bug that appended something per-conversion to a registry id
        // would pass the pattern on every job and add a series on every job; §9's "cardinality is
        // bounded" would stop being true one conversion at a time.
        var guard = new CardinalityGuard(3);

        guard.Admit("F-PARSE-a").ShouldBeTrue();
        guard.Admit("F-PARSE-b").ShouldBeTrue();
        guard.Admit("F-PARSE-a").ShouldBeTrue();
        guard.Admit("F-PARSE-c").ShouldBeTrue();
        guard.Admit("F-PARSE-d").ShouldBeFalse();

        // And the values already being published keep being published: a gap in a chart is legible,
        // a chart that silently re-scopes itself is not.
        guard.Admit("F-PARSE-a").ShouldBeTrue();
        guard.Admitted.ShouldBe(3);
        guard.IsFull.ShouldBeTrue();
    }

    [Fact]
    public void A_cardinality_guard_refuses_a_ceiling_that_is_not_positive()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new CardinalityGuard(0));
        Should.Throw<ArgumentOutOfRangeException>(() => new CardinalityGuard(-1));
        Should.Throw<ArgumentNullException>(() => new CardinalityGuard(1).Admit(null!));
    }

    [Theory]
    [InlineData("F-PARSE-workbook")]
    [InlineData("F-CF-databar")]
    [InlineData("F-SEC-zip-bomb-guard")]
    public void An_id_of_the_registry_shape_is_accepted(string id) =>
        PlaygroundLabelValues.IsFeatureId(id).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("F-NOPE-thing")]           // an AREA the schema does not enumerate
    [InlineData("F-PARSE-Workbook")]       // upper case: a different Prometheus series
    [InlineData("f-parse-workbook")]       // lower-case prefix
    [InlineData("F-PARSE-")]               // no slug
    [InlineData("PARSE-workbook")]         // no F- prefix
    [InlineData("Sheet1!B7")]              // content
    public void A_value_that_is_not_a_registry_id_is_refused(string? value) =>
        PlaygroundLabelValues.IsFeatureId(value).ShouldBeFalse();

    [Theory]
    [InlineData("W0001")]
    [InlineData("W8109")]
    [InlineData("W9001")]
    public void A_W_code_is_accepted(string code) =>
        PlaygroundLabelValues.IsWarningCode(code).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("W123")]
    [InlineData("W12345")]
    [InlineData("w8109")]
    [InlineData("E8109")]
    [InlineData("W810x")]
    public void A_value_that_is_not_a_W_code_is_refused(string? value) =>
        PlaygroundLabelValues.IsWarningCode(value).ShouldBeFalse();

    [Theory]
    [InlineData("conversion-ready")]
    [InlineData("welcome")]
    [InlineData("a1")]
    public void A_template_identifier_is_accepted(string template) =>
        PlaygroundLabelValues.IsEmailTemplate(template).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Conversion-Ready")]
    [InlineData("conversion ready")]
    [InlineData("-conversion")]
    [InlineData("conversion--ready")]
    [InlineData("someone@example.invalid")]
    public void A_value_that_is_not_a_template_identifier_is_refused(string? value) =>
        PlaygroundLabelValues.IsEmailTemplate(value).ShouldBeFalse();

    /// <summary>
    /// Every <c>id:</c> in <c>spec/features.yaml</c>, read with a regex rather than a YAML parser.
    /// </summary>
    /// <remarks>
    /// A parser would mean a package, and this lane's dependency rule asks for an M1-queue item per
    /// package (apps/README.md, "Dependencies"). The registry writes one flow mapping per line —
    /// <c>- { id: F-PARSE-workbook, area: PARSE, … }</c> — so a line scan reads it exactly, and the
    /// count assertion in the first row is what fails if the file's shape ever changes under it.
    /// </remarks>
    private static IReadOnlyList<string> RegistryIds() =>
    [
        .. IdPattern().Matches(RepoFiles.ReadText(RepoFiles.FeatureRegistry))
            .Select(match => match.Groups["id"].Value),
    ];

    [GeneratedRegex(@"\bid:\s*(?<id>\S+?)\s*[,}]", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
