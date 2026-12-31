using System.Text;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.3's <c>mc:AlternateContent</c> rule: which branch is taken, what happens when none
/// can be, and that the filter is invisible to the reader it wraps.
/// </summary>
public sealed class AlternateContentTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Unknown = "http://example.invalid/not-understood";
    private const string SheetDrawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";

    /// <summary>What one pass through the filter saw.</summary>
    private sealed record Filtered(
        IReadOnlyList<string> Elements,
        IReadOnlyList<string> Texts,
        IReadOnlyCollection<string> Ignorable,
        IReadOnlyList<ReportWarning> Warnings,
        IReadOnlyList<FeatureEntry> Features)
    {
        internal string Text => string.Concat(Texts);

        /// <summary>
        /// How many <c>mc:AlternateContent</c> elements this pass dropped, read off the
        /// <c>F-PARSE-mc-compat</c> occurrence. It was W1029's count until RE-1148 retired the
        /// warning; the occurrence carried the same number all along and is now the only record,
        /// which is the whole of what §2.3 changed.
        /// </summary>
        internal int Skips => Features
            .Where(static entry => string.Equals(
                entry.Id,
                Rendlio.Report.Features.F_PARSE_McCompat,
                StringComparison.Ordinal))
            .Sum(static entry => entry.Count);
    }

    public static TheoryData<string> UnderstoodNamespaces => new()
    {
        OoxmlNamespaces.SpreadsheetMl,
        OoxmlNamespaces.OfficeDocumentRelationships,
        OoxmlNamespaces.MarkupCompatibility,
        OoxmlNamespaces.SpreadsheetMlAc,
        OoxmlNamespaces.SpreadsheetMlRevision,
    };

    [Fact]
    public void An_unsatisfiable_choice_yields_to_the_fallback()
    {
        Filtered filtered = Run(Wrap(
            $"""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""));

        filtered.Text.ShouldBe("fallback");
        filtered.Elements.ShouldBe(["root@0", "b@1"]);
        filtered.Skips.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(UnderstoodNamespaces))]
    public void Every_namespace_in_the_understood_set_satisfies_a_choice(string uri)
    {
        // §2.3 lists five namespaces. Each is asserted separately: a set that silently lost one
        // would still pass a test that only exercised the popular one. The namespace under test
        // is always bound to "p" so the document cannot collide with the mc declaration it needs.
        string xml =
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:p="{uri}"><mc:AlternateContent><mc:Choice Requires="p"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback></mc:AlternateContent></root>""";

        Run(xml).Text.ShouldBe("choice", uri);
    }

    [Fact]
    public void A_choice_requiring_several_prefixes_needs_all_of_them()
    {
        // "all resolve into that set" — one bad prefix out of two is enough to reject.
        Filtered filtered = Run(Wrap(
            """<mc:Choice Requires="x14ac un"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""));

        filtered.Text.ShouldBe("fallback");
    }

    [Fact]
    public void A_choice_requiring_only_understood_prefixes_wins_over_its_fallback()
    {
        Filtered filtered = Run(Wrap(
            """<mc:Choice Requires="x14ac mc"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""));

        filtered.Text.ShouldBe("choice");
    }

    [Fact]
    public void A_requires_value_separated_by_a_tab_still_names_two_prefixes()
    {
        // ECMA-376 Part 3 types @Requires as a whitespace-separated list, and
        // AlternateContent.SplitRequires splits on all whitespace rather than on the space alone
        // precisely so a tab-separated value names two prefixes. Nothing exercised that: every
        // other multi-prefix value in this assembly is space-separated, so a split narrowed to
        // ' ' — the obvious simplification, and the one the helper's own doc-comment warns
        // about — passes the whole suite while reading this document as ONE prefix that binds to
        // nothing. The branch would then lose, and content the engine is supposed to render
        // would be dropped under W1029.
        //
        // The tab has to be written as a character reference. XML 1.0 §3.3.3 normalises a
        // LITERAL tab in an attribute value to a space, so `Requires="x14ac<TAB>mc"` typed into
        // a part never reaches this code as a tab at all; `&#9;` is appended to the normalised
        // value as itself and does. Measured through XmlReader before this test was written.
        Filtered filtered = Run(Wrap(
            """<mc:Choice Requires="x14ac&#9;mc"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""));

        filtered.Text.ShouldBe(
            "choice",
            "Both prefixes are in the §2.3 understood set, so the Choice wins — unless the value "
                + "was read as the single prefix \"x14ac\\tmc\", which binds to nothing.");
        filtered.Skips.ShouldBe(0);
    }

    [Fact]
    public void The_first_satisfiable_choice_wins()
    {
        Filtered filtered = Run(Wrap(
            """<mc:Choice Requires="un"><a>first</a></mc:Choice><mc:Choice Requires="x14ac"><b>second</b></mc:Choice><mc:Choice Requires="mc"><c>third</c></mc:Choice><mc:Fallback><d>fallback</d></mc:Fallback>"""));

        filtered.Text.ShouldBe("second");
    }

    [Fact]
    public void No_satisfiable_choice_and_no_fallback_skips_the_element_and_warns()
    {
        Filtered filtered = Run(Wrap("""<mc:Choice Requires="un"><a>dropped</a></mc:Choice>"""));

        filtered.Text.ShouldBeEmpty();
        filtered.Elements.ShouldBe(["root@0"]);
        filtered.Skips.ShouldBe(1);

        // No warning at all. §2.3 since RE-1148 makes the skip an occurrence and nothing else:
        // W1029 stated the same fact about the same part with no count and no location the entry
        // lacks, so it was one thing said twice. Asserted as an empty array rather than as an
        // absent W1029, because "this skip says nothing in `warnings`" is the claim.
        filtered.Warnings.ShouldBeEmpty();

        // The occurrence is what carries the drop now, and FS-00 §3 requires exactly this: the
        // record at the moment of decision, in the array a consumer checking statuses reads.
        FeatureEntry entry = filtered.Features.ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_PARSE_McCompat);
        entry.Status.ShouldBe(FeatureStatus.Skipped);
        entry.Count.ShouldBe(1);

        // The location spelling FS-01 OPEN-12 governs: a skipped element has no cell and no
        // sheet to name, so the part goes in objectId. Asserted here for the same reason the
        // strict workbook's occurrence asserts it — OPEN-12 is unresolved, and a change to the location
        // model has to show up as a failing test rather than as a quietly different report.
        ReportLocation location = entry.Locations.ShouldHaveSingleItem();
        location.ObjectId.ShouldBe("part.xml");
        location.Sheet.ShouldBeNull();
        location.Ref.ShouldBeNull();
    }

    [Fact]
    public void A_fallback_before_a_satisfiable_choice_still_wins()
    {
        // Pins a known limitation rather than a desired behaviour. ECMA-376 Part 3 fixes the
        // content model as Choice+ then an optional Fallback, so this markup is schema-invalid;
        // honouring §2.3's position-independent wording for it would mean buffering the Fallback
        // subtree, which the filter cannot do and stay streaming (FS-01 §3). Asserted so the
        // limitation is visible and any future change to it is deliberate.
        Filtered filtered = Run(Wrap(
            """<mc:Fallback><b>fallback</b></mc:Fallback><mc:Choice Requires="x14ac"><a>choice</a></mc:Choice>"""));

        filtered.Text.ShouldBe("fallback");
        filtered.Skips.ShouldBe(0);
    }

    [Fact]
    public void Two_skipped_elements_aggregate_into_one_feature_entry()
    {
        // FS-09 §6 aggregates on (featureId, status): two drops are one entry with count 2, not
        // two entries.
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}"><mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent><mc:AlternateContent><mc:Choice Requires="un"><b/></mc:Choice></mc:AlternateContent></root>""");

        filtered.Features.ShouldHaveSingleItem().Count.ShouldBe(2);
    }

    [Fact]
    public void An_empty_alternate_content_element_warns_rather_than_passing_silently()
    {
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}"><mc:AlternateContent/></root>""");

        filtered.Skips.ShouldBe(1);
        filtered.Elements.ShouldBe(["root@0"]);
    }

    [Fact]
    public void A_requires_naming_an_undeclared_prefix_does_not_win()
    {
        // The prefix resolves to nothing at all, which is not "into that set".
        Run(Wrap(
            """<mc:Choice Requires="nosuchprefix"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""))
            .Text.ShouldBe("fallback");
    }

    [Fact]
    public void A_choice_without_requires_does_not_win()
    {
        // ECMA-376 Part 3 makes @Requires mandatory. Markup without it states no requirement to
        // check, so it is not "a Choice whose @Requires prefixes all map into the set" — the
        // Fallback the format provides for this carries the content instead.
        Run(Wrap("""<mc:Choice><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""))
            .Text.ShouldBe("fallback");
    }

    [Fact]
    public void An_empty_winning_branch_still_suppresses_the_branches_after_it()
    {
        // A Fallback that contributes nothing is still the winner: falling through to a
        // rejected Choice would resurrect content §2.3 just excluded.
        Filtered filtered = Run(Wrap(
            """<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback/>"""));

        filtered.Text.ShouldBeEmpty();
        filtered.Elements.ShouldBe(["root@0"]);
    }

    /// <summary>
    /// The content of an <c>mc:Choice</c> that is not understood is as lost behind an empty
    /// <c>mc:Fallback</c> as without one, and an empty <c>mc:Choice</c> that wins loses nothing.
    /// </summary>
    [Theory]
    [InlineData("""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback/>""", 1)]
    [InlineData("""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback></mc:Fallback>""", 1)]
    [InlineData("""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback> <!-- none --> </mc:Fallback>""", 1)]
    [InlineData("""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback><b/></mc:Fallback>""", 0)]
    [InlineData("""<mc:Choice Requires="un"><a>choice</a></mc:Choice>""", 1)]
    [InlineData("""<mc:Choice Requires="x14ac"/><mc:Fallback/>""", 0)]
    [InlineData("""<mc:Choice Requires="x14ac"></mc:Choice><mc:Fallback/>""", 0)]
    public void An_empty_fallback_loses_the_content_as_a_missing_one_does(string branches, int skips) =>
        Run(Wrap(branches)).Skips.ShouldBe(skips);

    [Fact]
    public void An_empty_fallback_inside_a_fallback_is_one_loss()
    {
        const string Inner =
            """<mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice><mc:Fallback></mc:Fallback></mc:AlternateContent>""";

        Filtered filtered = Run(Wrap($"""<mc:Choice Requires="un"><a/></mc:Choice><mc:Fallback>{Inner}</mc:Fallback>"""));

        filtered.Elements.ShouldBe(["root@0"]);
        filtered.Skips.ShouldBe(1);
    }

    /// <summary>
    /// In the drawing of a sheet a loss is one that a newer Excel shows on the page; in any other part, or
    /// where the content asks for what is not Microsoft's, nobody can say so.
    /// </summary>
    [Theory]
    [InlineData(SheetDrawing, "ink", "<mc:Fallback/>", FeatureStatus.Unsupported)]
    [InlineData(SheetDrawing, "ink", "<mc:Fallback></mc:Fallback>", FeatureStatus.Unsupported)]
    [InlineData(SheetDrawing, "ink", "", FeatureStatus.Unsupported)]
    [InlineData(SheetDrawing, "x14ac ink", "", FeatureStatus.Unsupported)]
    [InlineData(SheetDrawing, "un", "<mc:Fallback/>", FeatureStatus.Skipped)]
    [InlineData(SheetDrawing, "ink un", "", FeatureStatus.Skipped)]
    [InlineData(SheetDrawing, "ink nowhere", "", FeatureStatus.Skipped)]
    [InlineData(Main, "ink", "", FeatureStatus.Skipped)]
    public void What_a_drawing_loses_is_missing_from_the_page(string root, string requires, string fallback, FeatureStatus status)
    {
        string part = $"""<root xmlns="{root}" xmlns:mc="{Mc}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}" xmlns:un="{Unknown}" xmlns:ink="http://schemas.microsoft.com/office/drawing/2016/ink"><mc:AlternateContent><mc:Choice Requires="{requires}"><a/></mc:Choice>{fallback}</mc:AlternateContent></root>""";

        Run(part).Features.ShouldHaveSingleItem().Status.ShouldBe(status);
    }

    [Fact]
    public void Spliced_content_arrives_at_the_depth_it_would_have_had_inline()
    {
        // The property that makes the filter usable by a reader that tracks nesting by depth:
        // <b> is a child of <root>, so it must be reported at depth 1 even though the wrapper
        // and the branch element put it at 3 in the underlying stream.
        Filtered wrapped = Run(Wrap("""<mc:Fallback><b>x</b></mc:Fallback>"""));
        Filtered inline = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}"><b>x</b></root>""");

        wrapped.Elements.ShouldBe(inline.Elements);
    }

    [Fact]
    public void Nested_alternate_content_resolves_at_every_level()
    {
        string inner =
            """<mc:AlternateContent><mc:Choice Requires="un"><deep>no</deep></mc:Choice><mc:Fallback><deep>yes</deep></mc:Fallback></mc:AlternateContent>""";
        Filtered filtered = Run(Wrap(
            $"""<mc:Choice Requires="un"><a>no</a></mc:Choice><mc:Fallback><b>{inner}</b></mc:Fallback>"""));

        filtered.Text.ShouldBe("yes");

        // Depth still corrects: <b> is a child of root, <deep> a child of <b>.
        filtered.Elements.ShouldBe(["root@0", "b@1", "deep@2"]);
        filtered.Skips.ShouldBe(0);
    }

    [Fact]
    public void Content_after_a_resolved_element_is_unaffected()
    {
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}"><mc:AlternateContent><mc:Choice Requires="un"><a>no</a></mc:Choice><mc:Fallback><b>yes</b></mc:Fallback></mc:AlternateContent><after>tail</after></root>""");

        filtered.Text.ShouldBe("yestail");
        filtered.Elements.ShouldBe(["root@0", "b@1", "after@1"]);
    }

    [Fact]
    public void Ignorable_namespaces_are_recorded_and_never_warned_about()
    {
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}" xmlns:un="{Unknown}" mc:Ignorable="x14ac un"><row x14ac:dyDescent="0.25"><un:thing>ignored</un:thing></row></root>""");

        filtered.Ignorable.ShouldBe([OoxmlNamespaces.SpreadsheetMlAc, Unknown], ignoreOrder: true);

        // FS-01 gives no code for unfamiliar markup inside a part — W1009 is about unknown
        // parts — so honouring mc:Ignorable is observable exactly as silence.
        filtered.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_part_with_no_alternate_content_passes_through_untouched()
    {
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}"><a>one</a><b><c>two</c></b></root>""");

        filtered.Elements.ShouldBe(["root@0", "a@1", "b@1", "c@2"]);
        filtered.Text.ShouldBe("onetwo");
        filtered.Warnings.ShouldBeEmpty();
        filtered.Ignorable.ShouldBeEmpty();
    }

    [Fact]
    public void Two_unresolvable_elements_warn_once_each()
    {
        Filtered filtered = Run(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}"><mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent><mc:AlternateContent><mc:Choice Requires="un"><b/></mc:Choice></mc:AlternateContent></root>""");

        filtered.Skips.ShouldBe(2);
    }

    [Fact]
    public void The_factory_rejects_null_arguments()
    {
        var report = new ReportBuilder(ParseWarnings.Messages);
        using var stream = new MemoryStream("<a/>"u8.ToArray());
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader inner = GuardedXml.CreateReader(stream, governor, "part.xml");

        Should.Throw<ArgumentNullException>(() => AlternateContent.CreateReader(null!, report, "p.xml"));
        Should.Throw<ArgumentNullException>(() => AlternateContent.CreateReader(inner, null!, "p.xml"));
        Should.Throw<ArgumentNullException>(() => AlternateContent.CreateReader(inner, report, null!));
    }

    /// <summary>An <c>mc:AlternateContent</c> holding <paramref name="branches"/>, inside a root.</summary>
    private static string Wrap(string branches) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}" xmlns:un="{Unknown}"><mc:AlternateContent>{branches}</mc:AlternateContent></root>""";

    private static Filtered Run(string xml)
    {
        var report = new ReportBuilder(ParseWarnings.Messages);
        var elements = new List<string>();
        var texts = new List<string>();

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using AlternateContentReader filtered = AlternateContent.Create(guarded, report, "part.xml");

        while (filtered.Read())
        {
            switch (filtered.NodeType)
            {
                case XmlNodeType.Element:
                    elements.Add(filtered.LocalName + "@" + filtered.Depth.ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case XmlNodeType.Text:
                    texts.Add(filtered.Value);
                    break;
                default:
                    break;
            }
        }

        CompatibilityReport sealed_ = GraphRun.Seal(report);
        return new Filtered(
            elements,
            texts,
            [.. filtered.IgnorableNamespaces],
            sealed_.Warnings,
            sealed_.Features);
    }
}
