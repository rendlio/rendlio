using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The six Excel-authored probe workbooks under <c>spec/fixtures/CHT/</c> still carry the markup
/// FS-05's M4 sections were measured from — §3.3, §3.6, §4.5, §4.8, §5.1 and §5.2.
/// </summary>
/// <remarks>
/// <para><b>Why these assertions exist.</b> RE-1163 landed the six workbooks as
/// fixtures-before-implementation: no family in them renders yet, so nothing in this project reads
/// their chart parts at all. Until one does, they are named in three places — a package census, a
/// worksheet-order census and a compression census — and every one of those asks a question about
/// the <em>container</em>. A workbook could therefore be re-authored with its charts changed, keep
/// its shape, and leave a dozen normative FS-05 sentences resting on markup no longer in the tree.
/// The sentences those sections state as <em>what Excel wrote</em> are exactly the ones a committed
/// package can settle without an oracle rig, and they are settled here.</para>
/// <para><b>What is deliberately not here.</b> Everything FS-05's M4 sections take off the exported
/// PDF — the label offsets of §4.8's placement table, §3.6's fitted ⅙ tension, §4.5's 26.20 pt
/// inset, §3.3's radius law — is a reading of a rendering, not of a package, and its evidence is
/// the probe record plus the rig. Asserting a rendering from bytes here would be transcription.
/// What a package proves is the other half: that the constructs those readings were taken over are
/// present, and in the shape the sections describe.</para>
/// <para><b>Two traps are pinned rather than described</b>, because both are cases where Excel
/// writes the same element twice at different scopes with contradicting values, and an
/// implementation that reads the wrong one is wrong silently and looks plausible:
/// <see cref="Every_label_shows_the_value_on_the_series_and_nothing_on_the_chart_type_element"/> and
/// <see cref="The_smooth_flag_on_the_series_is_contradicted_by_the_one_on_the_chart_type_element"/>.</para>
/// </remarks>
public sealed class Fs05M4ProbeFixtureTests
{
    /// <summary>The ChartML namespace, which every element named below is in.</summary>
    private static readonly XNamespace C =
        "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private const string DataLabels = "CHT/data-labels-defaults";
    private const string SecondaryAxis = "CHT/secondary-axis";
    private const string DateAxis = "CHT/date-axis";
    private const string Smooth = "CHT/smooth-curves";
    private const string ManualLayout = "CHT/manual-layout";
    private const string PieExplosion = "CHT/pie-explosion";

    /// <summary>The five flags FS-05 §4.8 says Excel writes on every <c>c:dLbls</c>.</summary>
    private static readonly string[] LabelFlags =
        ["showLegendKey", "showVal", "showCatName", "showSerName", "showPercent"];

    /// <summary>
    /// One chart part per worksheet, which is the shape every reading in the record was taken
    /// through: one exported PDF page is one chart.
    /// </summary>
    /// <remarks>
    /// The anchor for every other assertion in this class. Each one below walks a fixture's parts
    /// and asserts something of each; a glob that had stopped matching would walk nothing and every
    /// one of them would pass over an empty sequence. The counts are asserted first, and separately,
    /// so a failure reads as "the fixture changed" rather than as a dozen unrelated ones.
    /// </remarks>
    [Fact]
    public void The_six_probe_workbooks_hold_the_thirty_six_chart_parts_the_M4_sections_were_measured_from()
    {
        (string Fixture, int Parts)[] expected =
        [
            (DataLabels, 18),
            (SecondaryAxis, 3),
            (DateAxis, 3),
            (Smooth, 4),
            (ManualLayout, 3),
            (PieExplosion, 5),
        ];

        foreach ((string fixture, int parts) in expected)
        {
            Charts(fixture).Count.ShouldBe(parts, fixture);
        }

        expected.Sum(static row => row.Parts).ShouldBe(36);
    }

    /// <summary>
    /// FS-05 §4.8's scope ladder, and the trap in it: the <c>c:dLbls</c> Excel writes on the
    /// chart-type element shows <em>nothing</em>, and the one on the <c>c:ser</c> shows the value.
    /// </summary>
    /// <remarks>
    /// A reader that takes the chart-type element's flags as the series default renders no label at
    /// all on any of these eighteen charts — every one of which was authored by asking Excel for a
    /// default data label. §4.8 states the precedence ("on a <c>c:ser</c> it governs that series, on
    /// a chart-type element it governs every series in it"), so the section is right; this holds the
    /// bytes that make getting it wrong a silent blank rather than an exception.
    /// </remarks>
    [Fact]
    public void Every_label_shows_the_value_on_the_series_and_nothing_on_the_chart_type_element()
    {
        foreach (ChartPart chart in Charts(DataLabels))
        {
            IReadOnlyList<XElement> labels = [.. chart.Root.Descendants(C + "dLbls")];
            labels.Count.ShouldBe(2, chart.Name);

            XElement series = Single(labels, static label => label.Parent?.Name.LocalName == "ser");
            XElement family = Single(labels, IsChartType);

            // Excel writes all five explicitly, on both, on every family — pie included.
            foreach (string flag in LabelFlags)
            {
                Val(series.Element(C + flag)).ShouldNotBeNull($"{flag} on the series of {chart.Name}");
                Val(family.Element(C + flag)).ShouldNotBeNull($"{flag} on the family of {chart.Name}");
            }

            Val(series.Element(C + "showVal")).ShouldBe("1", chart.Name);

            foreach (string flag in LabelFlags.Where(static flag => flag != "showVal"))
            {
                Val(series.Element(C + flag)).ShouldBe("0", $"{flag} on the series of {chart.Name}");
            }

            foreach (string flag in LabelFlags)
            {
                Val(family.Element(C + flag)).ShouldBe("0", $"{flag} on the family of {chart.Name}");
            }

            // §4.8's third scope, the per-point c:dLbl keyed by c:idx, is stated by the section and
            // measured by nothing in this fixture. Asserted as an absence so a re-authoring that
            // adds one arrives as a failure here rather than as an untested arm.
            chart.Root.Descendants(C + "dLbl").ShouldBeEmpty(chart.Name);
        }
    }

    /// <summary>
    /// §4.8's number-format source: Excel writes no <c>c:numFmt</c> inside a <c>c:dLbls</c> for an
    /// ordinary label, so the cached value's own <c>formatCode</c> is what a label is formatted by.
    /// </summary>
    /// <remarks>
    /// The claim is an absence, so the count of <c>c:numFmt</c> elements <em>outside</em> a
    /// <c>c:dLbls</c> is asserted beside it: an element name that had stopped matching would make
    /// the absence trivially true and this fixture — one of whose eighteen sheets carries a money
    /// format precisely to exercise the cache source — say nothing at all.
    /// </remarks>
    [Fact]
    public void No_data_label_carries_a_number_format_though_the_same_parts_carry_thirty()
    {
        int inside = 0;
        int outside = 0;

        foreach (ChartPart chart in Charts(DataLabels))
        {
            foreach (XElement format in chart.Root.Descendants(C + "numFmt"))
            {
                if (format.Ancestors(C + "dLbls").Any())
                {
                    inside++;
                }
                else
                {
                    outside++;
                }
            }
        }

        inside.ShouldBe(0);
        outside.ShouldBe(30);
    }

    /// <summary>
    /// §4.8's two tables read off the markup: the nine position tokens the probe set, and the eight
    /// parts that state none — the default case the per-family table exists to give a meaning to.
    /// </summary>
    /// <remarks>
    /// The leader-line half is Open 19's premise and is held here for the same reason: the row says
    /// no leader line was drawn <em>because</em> the build wrote <c>c:showLeaderLines val="0"</c>,
    /// and a re-authoring that wrote a <c>1</c> would leave the row's reasoning false while its
    /// conclusion still read as measured. Excel writes the flag on every <em>series</em>' labels and
    /// on the chart-type element of the three pies alone, which is the scope split the assertion
    /// below states rather than averages over.
    /// </remarks>
    [Fact]
    public void The_nine_position_tokens_are_stated_and_eight_parts_state_none()
    {
        IReadOnlyList<ChartPart> charts = Charts(DataLabels);

        IReadOnlyList<string> tokens =
        [
            .. charts.SelectMany(static chart => chart.Root.Descendants(C + "dLblPos"))
                .Select(Val)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        tokens.ShouldBe(["b", "bestFit", "ctr", "inBase", "inEnd", "l", "outEnd", "r", "t"]);

        charts.Count(static chart => !chart.Root.Descendants(C + "dLblPos").Any()).ShouldBe(8);

        // Every series-level c:dLbls carries the flag, on every family; the chart-type-level one
        // carries it on the three pies alone. Both scopes are asserted because "no leader line was
        // requested" is a claim about the whole workbook, and a flag read off the wrong scope would
        // find nothing on fifteen of the eighteen.
        foreach (ChartPart chart in charts)
        {
            XElement series = Single(chart.Root.Descendants(C + "dLbls"), static label =>
                label.Parent?.Name.LocalName == "ser");

            Val(series.Element(C + "showLeaderLines")).ShouldBe("0", chart.Name);
        }

        IReadOnlyList<string> pies =
        [
            .. charts.Where(static chart => chart.Root.Descendants(C + "dLbls")
                    .Where(IsChartType)
                    .Any(static label => label.Element(C + "showLeaderLines") is not null))
                .Select(static chart => chart.Name)
                .Order(StringComparer.Ordinal),
        ];

        pies.ShouldBe(["xl/charts/chart15.xml", "xl/charts/chart16.xml", "xl/charts/chart5.xml"]);

        charts.SelectMany(static chart => chart.Root.Descendants(C + "showLeaderLines"))
            .Select(Val)
            .ShouldAllBe(value => value == "0");
    }

    /// <summary>
    /// §5.1's binding rule, and the reason it is stated as a rule: on both secondary-axis charts the
    /// four axes are written <c>catAx valAx valAx catAx</c>, so pairing them by document order binds
    /// the secondary value axis to the <em>primary</em> category axis.
    /// </summary>
    /// <remarks>
    /// Each chart-type element names its own <c>c:axId</c> pair and every id resolves to exactly one
    /// axis, which is the graph §5.1 requires be followed. The third part is the control: moving
    /// <em>every</em> series to the secondary axis leaves Excel writing one pair, so a rule keyed on
    /// "two chart-type elements" rather than on "more than one <c>c:valAx</c>" would find a
    /// secondary group here that does not exist.
    /// </remarks>
    [Fact]
    public void Each_chart_type_element_names_its_own_axis_pair_and_document_order_would_mispair_them()
    {
        IReadOnlyList<ChartPart> charts = Charts(SecondaryAxis);

        foreach (ChartPart chart in charts.Take(2))
        {
            IReadOnlyList<XElement> axes = [.. Axes(chart.Root)];

            axes.Select(static axis => axis.Name.LocalName)
                .ShouldBe(["catAx", "valAx", "valAx", "catAx"], chart.Name);

            IReadOnlyList<XElement> plots = [.. ChartTypes(chart.Root)];
            plots.Count.ShouldBe(2, chart.Name);

            foreach (XElement plot in plots)
            {
                IReadOnlyList<string> pair =
                [
                    .. plot.Elements(C + "axId").Select(Val).OfType<string>(),
                ];

                pair.Count.ShouldBe(2, chart.Name);

                foreach (string id in pair)
                {
                    axes.Count(axis => Val(axis.Element(C + "axId")) == id).ShouldBe(1, id);
                }
            }

            XElement secondary = Single(axes, static axis =>
                axis.Name.LocalName == "valAx" && Val(axis.Element(C + "crosses")) == "max");
            XElement primary = Single(axes, static axis =>
                axis.Name.LocalName == "valAx" && Val(axis.Element(C + "crosses")) == "autoZero");

            Val(secondary.Element(C + "axPos")).ShouldBe("r", chart.Name);
            Val(primary.Element(C + "axPos")).ShouldBe("l", chart.Name);

            // "Gridlines come from the primary only" — Excel wrote exactly one set, on the primary.
            Single(axes, static axis => axis.Element(C + "majorGridlines") is not null)
                .ShouldBeSameAs(primary, chart.Name);

            // "The secondary group's category axis is normally deleted" — exactly one axis carries
            // the flag, it is a c:catAx, and it is the one the SECOND chart-type element names.
            XElement deleted = Single(axes, static axis => Val(axis.Element(C + "delete")) == "1");
            deleted.Name.LocalName.ShouldBe("catAx", chart.Name);
            plots[1].Elements(C + "axId")
                .Select(Val)
                .ShouldContain(Val(deleted.Element(C + "axId")), chart.Name);
        }

        // The control: every series on the secondary axis is one group again, not two.
        ChartPart collapsed = charts[2];
        Axes(collapsed.Root).Select(static axis => axis.Name.LocalName).ShouldBe(["catAx", "valAx"]);
        Single(ChartTypes(collapsed.Root)).Elements(C + "ser").Count().ShouldBe(2);
    }

    /// <summary>
    /// §5.2's markup: a <c>c:dateAx</c> rather than a <c>c:catAx</c>, a <c>c:baseTimeUnit</c> Excel
    /// writes always, and the automatic major step — both <c>c:majorUnit</c> and
    /// <c>c:majorTimeUnit</c> absent — that the section's "one base time unit" default is the
    /// meaning of.
    /// </summary>
    /// <remarks>
    /// <c>c:auto</c> is asserted in both its values because §5.2 gives them different meanings
    /// (<c>1</c> records that Excel chose the date axis, <c>0</c> that it was told) and states that
    /// the two produce identical geometry — a claim with nothing behind it if the fixture only ever
    /// carried one of them.
    /// </remarks>
    [Fact]
    public void Every_date_axis_states_a_base_time_unit_and_no_major_unit_at_all()
    {
        IReadOnlyList<ChartPart> charts = Charts(DateAxis);

        IReadOnlyList<XElement> axes =
        [
            .. charts.Select(static chart => Single(chart.Root.Descendants(C + "dateAx"))),
        ];

        charts.SelectMany(static chart => chart.Root.Descendants(C + "catAx")).ShouldBeEmpty();

        axes.Select(static axis => Val(axis.Element(C + "baseTimeUnit")))
            .ShouldBe(["days", "days", "months"]);

        axes.Select(static axis => Val(axis.Element(C + "auto"))).ShouldBe(["0", "1", "0"]);

        charts.SelectMany(static chart => chart.Root.Descendants(C + "majorUnit")).ShouldBeEmpty();
        charts.SelectMany(static chart => chart.Root.Descendants(C + "majorTimeUnit")).ShouldBeEmpty();

        foreach (XElement axis in axes)
        {
            Val(axis.Element(C + "lblOffset")).ShouldBe("100");

            // §5.2's label source: sourceLinked, so the cached value's own formatCode is what FS-02
            // is handed. Excel wrote the cell's date format beside it.
            XElement format = Single(axis.Elements(C + "numFmt"));
            ((string?)format.Attribute("sourceLinked")).ShouldBe("1");
            ((string?)format.Attribute("formatCode")).ShouldNotBeNullOrWhiteSpace();
        }
    }

    /// <summary>
    /// §3.6's flag, and the second of this class's two scope traps: on the smoothed line Excel wrote
    /// <c>c:smooth val="1"</c> on the <c>c:ser</c> and <c>c:smooth val="0"</c> on the
    /// <c>c:lineChart</c> that holds it.
    /// </summary>
    /// <remarks>
    /// §3.2 states the rule in a paragraph whose every other subject is a series child
    /// (<c>c:marker/c:symbol</c>, the blanks run), so the series is what it means; an implementation
    /// that read the chart-type element instead would draw every curve in this fixture straight and
    /// raise nothing. The scatter half has no chart-type-level flag to be confused by — there the
    /// construct is <c>c:scatterStyle</c> — and is asserted beside it so the difference between the
    /// two families is a measured fact rather than an assumption.
    /// </remarks>
    [Fact]
    public void The_smooth_flag_on_the_series_is_contradicted_by_the_one_on_the_chart_type_element()
    {
        IReadOnlyList<ChartPart> charts = Charts(Smooth);

        SeriesSmooth(charts[0]).ShouldBe("1", charts[0].Name);
        FamilySmooth(charts[0]).ShouldBe("0", charts[0].Name);

        SeriesSmooth(charts[1]).ShouldBe("0", charts[1].Name);
        FamilySmooth(charts[1]).ShouldBe("0", charts[1].Name);

        foreach (ChartPart scatter in charts.Skip(2))
        {
            SeriesSmooth(scatter).ShouldBe("1", scatter.Name);
            FamilySmooth(scatter).ShouldBeNull(scatter.Name);
            Val(Single(scatter.Root.Descendants(C + "scatterStyle")))
                .ShouldBe("smoothMarker", scatter.Name);
        }
    }

    /// <summary>
    /// §4.5's markup: one <c>c:manualLayout</c> under the plot area's own <c>c:layout</c>,
    /// <c>edge</c> in both modes, no size mode at all, and the two <c>inner</c> fractions the
    /// section cites by value.
    /// </summary>
    /// <remarks>
    /// The two fractions are what makes §4.5's denominator measured rather than assumed — the same
    /// absolute inset authored at two frame widths — so they are read out of the bytes rather than
    /// left in prose. <see cref="XmlConvert.ToDouble(string)"/> rather than <c>double.Parse</c>: the
    /// attribute is an <c>xsd:double</c>, its spelling is the format's and not the running culture's,
    /// and the values Excel wrote are in exponent form.
    /// </remarks>
    [Fact]
    public void Every_manual_layout_states_edge_modes_and_no_size_mode()
    {
        IReadOnlyList<ChartPart> charts = Charts(ManualLayout);
        List<double> inner = [];

        foreach (ChartPart chart in charts)
        {
            XElement layout = Single(chart.Root.Descendants(C + "manualLayout"));

            layout.Parent?.Name.LocalName.ShouldBe("layout", chart.Name);
            layout.Parent?.Parent?.Name.LocalName.ShouldBe("plotArea", chart.Name);

            Val(layout.Element(C + "xMode")).ShouldBe("edge", chart.Name);
            Val(layout.Element(C + "yMode")).ShouldBe("edge", chart.Name);
            layout.Element(C + "wMode").ShouldBeNull(chart.Name);
            layout.Element(C + "hMode").ShouldBeNull(chart.Name);

            Fraction(layout, "w").ShouldBe(0.6, chart.Name);
            Fraction(layout, "h").ShouldBe(0.6, chart.Name);

            if (Val(layout.Element(C + "layoutTarget")) is "inner")
            {
                inner.Add(Fraction(layout, "x"));
            }
        }

        // The outer arm is the absence, which is what §4.5's table calls `outer`.
        charts.Count(static chart => chart.Root.Descendants(C + "layoutTarget").Any()).ShouldBe(2);

        inner.Select(static x => Math.Round(x, 7)).ShouldBe([0.0718681, 0.0479121]);
    }

    /// <summary>
    /// §3.3's two arms: <c>c:explosion</c> on the <c>c:ser</c> at three magnitudes, and the single
    /// <c>c:dPt</c> whose own explosion is the arm Open 21 carries.
    /// </summary>
    /// <remarks>
    /// The two arms are told apart by the element's <em>parent</em> and by nothing else — the
    /// element name and the value are identical, and the per-point one is written inside the series
    /// it belongs to — so a reader that took every <c>c:explosion</c> descendant of a <c>c:ser</c>
    /// would read the per-point chart as a whole-series explosion of 25 and apply §3.3's radius law
    /// to it, which the record measures as the wrong answer. The unexploded chart is here so "no
    /// explosion" is a measured state and not only an absent assertion.
    /// </remarks>
    [Fact]
    public void Three_explosions_sit_on_the_series_and_the_fourth_on_a_single_data_point()
    {
        IReadOnlyList<ChartPart> charts = Charts(PieExplosion);

        charts[0].Root.Descendants(C + "explosion").ShouldBeEmpty(charts[0].Name);

        string[] magnitudes = ["10", "25", "50"];

        foreach ((ChartPart chart, string expected) in charts.Skip(1).Take(3).Zip(magnitudes))
        {
            XElement explosion = Single(chart.Root.Descendants(C + "explosion"));

            explosion.Parent?.Name.LocalName.ShouldBe("ser", chart.Name);
            Val(explosion).ShouldBe(expected, chart.Name);
        }

        ChartPart single = charts[4];
        XElement point = Single(single.Root.Descendants(C + "explosion"));

        point.Parent?.Name.LocalName.ShouldBe("dPt", single.Name);
        Val(point).ShouldBe("25", single.Name);
        single.Root.Descendants(C + "dPt").Count().ShouldBe(1, single.Name);

        foreach (ChartPart chart in charts)
        {
            Val(Single(chart.Root.Descendants(C + "firstSliceAng"))).ShouldBe("0", chart.Name);
        }
    }

    /// <summary>One chart part of a committed probe workbook.</summary>
    /// <param name="Name">The part name inside the package.</param>
    /// <param name="Root">Its parsed root element.</param>
    private sealed record ChartPart(string Name, XElement Root);

    /// <summary>Whether an element is a chart-type element (FS-05 §1).</summary>
    /// <param name="element">The element whose parent is tested.</param>
    /// <returns><see langword="true"/> when its parent is a <c>c:*Chart</c>.</returns>
    private static bool IsChartType(XElement element) =>
        element.Parent?.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal) is true;

    /// <summary>A series' own <c>c:smooth</c>, which is the one §3.2's rule is about.</summary>
    /// <param name="chart">The chart part.</param>
    /// <returns>Its value.</returns>
    private static string? SeriesSmooth(ChartPart chart) =>
        Val(Single(chart.Root.Descendants(C + "smooth")
            .Where(static flag => flag.Parent?.Name.LocalName == "ser")));

    /// <summary>The chart-type element's <c>c:smooth</c>, or null where Excel wrote none.</summary>
    /// <param name="chart">The chart part.</param>
    /// <returns>Its value, or <see langword="null"/>.</returns>
    private static string? FamilySmooth(ChartPart chart) =>
        chart.Root.Descendants(C + "smooth").Where(IsChartType).Select(Val).SingleOrDefault();

    /// <summary>A layout fraction, read as the <c>xsd:double</c> it is.</summary>
    /// <param name="layout">The <c>c:manualLayout</c>.</param>
    /// <param name="name">The child's local name — <c>x</c>, <c>y</c>, <c>w</c> or <c>h</c>.</param>
    /// <returns>The fraction.</returns>
    private static double Fraction(XElement layout, string name) =>
        XmlConvert.ToDouble(Val(layout.Element(C + name)).ShouldNotBeNull(name));

    /// <summary>A plot's axes, in the order the part states them.</summary>
    /// <param name="chart">The chart part's root.</param>
    /// <returns>Every <c>c:catAx</c>, <c>c:valAx</c> and <c>c:dateAx</c>, in document order.</returns>
    private static IEnumerable<XElement> Axes(XElement chart) =>
        chart.Descendants()
            .Where(static element => element.Name.Namespace == C
                && element.Name.LocalName is "catAx" or "valAx" or "dateAx");

    /// <summary>A plot's chart-type children (FS-05 §1).</summary>
    /// <param name="chart">The chart part's root.</param>
    /// <returns>Every <c>c:*Chart</c> element under the plot area, in document order.</returns>
    private static IEnumerable<XElement> ChartTypes(XElement chart) =>
        chart.Descendants(C + "plotArea")
            .Elements()
            .Where(static element => element.Name.Namespace == C
                && element.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal));

    /// <summary>An element's <c>@val</c>, the attribute ChartML states almost every value in.</summary>
    /// <param name="element">The element, or null.</param>
    /// <returns>The attribute's value, or <see langword="null"/>.</returns>
    private static string? Val(XElement? element) => (string?)element?.Attribute("val");

    /// <summary>The one member of a sequence, failing the test when there is not exactly one.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="source">The sequence.</param>
    /// <returns>Its single member.</returns>
    private static T Single<T>(IEnumerable<T> source) => source.ToList().ShouldHaveSingleItem();

    /// <summary>The one member of a sequence matching a predicate.</summary>
    /// <typeparam name="T">The member type.</typeparam>
    /// <param name="source">The sequence.</param>
    /// <param name="predicate">The filter.</param>
    /// <returns>Its single matching member.</returns>
    private static T Single<T>(IEnumerable<T> source, Func<T, bool> predicate) =>
        source.Where(predicate).ToList().ShouldHaveSingleItem();

    /// <summary>
    /// Every <c>xl/charts/chartN.xml</c> part of a committed probe workbook, in N order.
    /// </summary>
    /// <param name="fixture">The fixture id, forward-slashed.</param>
    /// <returns>Each part, named and parsed.</returns>
    /// <remarks>
    /// Numeric order rather than the archive's, because the record indexes its observed tables by
    /// chart number and every assertion above that reads a part by position means that number. The
    /// parts are read straight out of the container rather than through <c>GuardedPackage</c>
    /// because the claim is about the bytes Excel wrote and not about how this engine reads them.
    /// </remarks>
    private static IReadOnlyList<ChartPart> Charts(string fixture)
    {
        using ZipArchive archive = ZipFile.OpenRead(RepoPaths.FixtureFile(fixture, "input.xlsx"));

        return
        [
            .. archive.Entries
                .Select(static entry => (Entry: entry, Number: Number(entry.FullName)))
                .Where(static pair => pair.Number is not null)
                .OrderBy(static pair => pair.Number!.Value)
                .Select(static pair => new ChartPart(pair.Entry.FullName, Load(pair.Entry))),
        ];
    }

    /// <summary>The N of <c>xl/charts/chartN.xml</c>, or null for any other part.</summary>
    /// <param name="name">The part name.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Null rather than a throw, so <c>chartEx</c>, <c>colors</c>, <c>style</c> and the
    /// <c>_rels</c> parts under the same prefix are skipped rather than reddening a fixture that
    /// legitimately carries them.
    /// </remarks>
    private static int? Number(string name)
    {
        const string Prefix = "xl/charts/chart";
        const string Suffix = ".xml";

        if (!name.StartsWith(Prefix, StringComparison.Ordinal)
            || !name.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        return int.TryParse(
            name[Prefix.Length..^Suffix.Length],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number)
            ? number
            : null;
    }

    /// <summary>One part, parsed.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its root element.</returns>
    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream content = entry.Open();

        return XElement.Load(content);
    }
}
