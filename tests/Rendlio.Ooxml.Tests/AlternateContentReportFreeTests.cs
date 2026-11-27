using System.Reflection;
using System.Text;
using System.Xml;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <see cref="AlternateContent.CreateReader(XmlReader, Action)"/> — the overload for a caller that
/// has no compat report to write to.
/// </summary>
/// <remarks>
/// What these have to prove is that "records nothing" is the <em>only</em> difference. FS-01 §2.3's
/// resolution has one implementation on purpose, and a second reader of the same bytes that chose a
/// different branch would not be reading it cosmetically differently — it would be counting content
/// the engine discards, or missing content the engine renders. So the resolution is asserted against
/// the reporting overload's, document for document, rather than restated here.
/// </remarks>
public sealed class AlternateContentReportFreeTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Unknown = "http://example.invalid/not-understood";

    /// <summary>
    /// A second unsatisfiable namespace, so a question about a <em>set</em> of requirements has
    /// two members to be a set of. Ordinally before <see cref="Unknown"/> and declared after it,
    /// which is what lets an assertion tell document order from sorted order.
    /// </summary>
    private const string AlsoUnknown = "http://example.invalid/also-not-understood";

    /// <summary>A root declaring both unsatisfiable namespaces, open.</summary>
    private const string RootOpen =
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}" xmlns:un2="{AlsoUnknown}">""";

    /// <summary>What one pass through a filter saw.</summary>
    /// <param name="Elements">Each element's local name and the depth it arrived at.</param>
    /// <param name="Text">Every text node, concatenated.</param>
    /// <param name="Ignorable">The part's <c>mc:Ignorable</c> union.</param>
    /// <param name="Skips">
    /// How many elements were skipped — the <c>F-PARSE-mc-compat</c> occurrence's count on the
    /// reporting side, callbacks on the report-free one. The two are the same number or the
    /// report-free caller is measuring something the engine is not. It was W1029's count until
    /// RE-1148 retired the warning; the occurrence is now the reporting side's whole record, and
    /// this comparison is unchanged by that because it was always about where the filter acts.
    /// </param>
    private sealed record Walk(
        IReadOnlyList<string> Elements,
        string Text,
        IReadOnlyList<string> Ignorable,
        int Skips);

    /// <summary>
    /// One document per branch the filter can take. A single happy-path document would let the
    /// overloads agree on the easy case and diverge on the ones that decide a count.
    /// </summary>
    public static TheoryData<string> Documents => [.. AllDocuments];

    private static readonly string[] AllDocuments =
    [
        // A Choice nobody can satisfy yields to the Fallback.
        Wrap("""<mc:Choice Requires="un"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""),

        // A satisfiable Choice beats the Fallback beside it.
        Wrap("""<mc:Choice Requires="x14ac"><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""),

        // First satisfiable wins, not last.
        Wrap("""<mc:Choice Requires="x14ac"><a>first</a></mc:Choice><mc:Choice Requires="mc"><b>second</b></mc:Choice>"""),

        // Neither an understood Choice nor a Fallback — the skip §2.3 records as an occurrence.
        Wrap("""<mc:Choice Requires="un"><a>choice</a></mc:Choice>"""),

        // The same skip with nothing at all inside it.
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}"><mc:AlternateContent/></root>""",

        // An empty winner contributes nothing and still suppresses what follows it.
        Wrap("""<mc:Choice Requires="x14ac"/><mc:Fallback><b>fallback</b></mc:Fallback>"""),

        // A Choice with no @Requires does not win (FS-01 OPEN-16).
        Wrap("""<mc:Choice><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""),

        // One unknown prefix among understood ones loses the whole branch. Every other row here
        // is all-understood or all-unknown, so without this one no walk crosses the boundary
        // inside a single @Requires — the shape the record's own reading turns on.
        Wrap("""<mc:Choice Requires="mc un"><a>choice</a></mc:Choice>"""),

        // A branch that carries an mc:AlternateContent of its own.
        Wrap($"""<mc:Fallback><outer><mc:AlternateContent xmlns:mc="{Mc}"><mc:Choice Requires="un"><a>inner-choice</a></mc:Choice><mc:Fallback><b>inner-fallback</b></mc:Fallback></mc:AlternateContent></outer></mc:Fallback>"""),

        // Two unresolvable elements, so a count rather than a flag is what has to agree.
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}"><mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent><keep>kept</keep><mc:AlternateContent><mc:Choice Requires="un"><b/></mc:Choice></mc:AlternateContent></root>""",

        // mc:Ignorable, which the filter captures rather than resolves.
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}" mc:Ignorable="un"><a>text</a></root>""",

        // A part with no markup compatibility in it at all.
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}"><a>one</a><b><c>two</c></b></root>""",
    ];

    [Theory]
    [MemberData(nameof(Documents))]
    public void The_report_free_overload_resolves_exactly_as_the_reporting_one_does(string xml)
    {
        Walk reporting = Reporting(xml);
        Walk free = ReportFree(xml);

        free.Elements.ShouldBe(reporting.Elements, xml);
        free.Text.ShouldBe(reporting.Text, xml);
        free.Ignorable.ShouldBe(reporting.Ignorable, xml);
        free.Skips.ShouldBe(
            reporting.Skips,
            "The callback fires exactly where the F-PARSE-mc-compat occurrence does, or a caller "
                + "with no compat report cannot tell that content was dropped.");
    }

    [Fact]
    public void The_document_table_reaches_both_outcomes_the_comparison_is_about()
    {
        // Self-check for the theory above: it compares two walks, and a table that had drifted to
        // documents the filter never acts on would agree perfectly while proving nothing. The two
        // outcomes that decide a measurement are a branch that yields content and an element that
        // is dropped, so both have to be in there.
        Walk[] walks = [.. AllDocuments.Select(ReportFree)];

        walks.ShouldContain(walk => walk.Skips > 0, "No document in the table is skipped.");
        walks.ShouldContain(
            walk => walk.Text.Length > 0,
            "No document in the table resolves to content.");
        walks.Sum(walk => walk.Skips).ShouldBeGreaterThan(1, "No document exercises a skip count.");

        // And one document has to reach two on its own. The sum above is satisfied by two
        // documents skipping once each, which is two flags rather than a count — so it would stay
        // green with the multi-skip row deleted from the table, and a callback that fired once per
        // part instead of once per element would agree with the occurrence everywhere the theory
        // looks.
        walks.ShouldContain(
            walk => walk.Skips > 1,
            "No single document in the table skips twice, so nothing here tells a count from a flag.");
    }

    [Fact]
    public void The_callback_arrives_at_the_element_it_is_about_and_not_at_the_end_of_the_part()
    {
        // "At the moment of the decision" is the whole difference between a signal a measurement
        // can attribute to a part's contents and a tally handed over after the fact.
        var seen = new List<string>();

        Read(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}"><before/><mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent><after/></root>""",
            () => seen.Add("skipped"),
            reader => seen.Add(reader.LocalName));

        seen.ShouldBe(["root", "before", "skipped", "after"]);
    }

    [Fact]
    public void The_overload_names_no_compat_report_type()
    {
        // The structural half of "this overload is takeable by a caller that must not bind
        // Rendlio.Report". A later, helpful `ReportBuilder?` parameter would red here, at the
        // seam, rather than in whichever downstream assembly's reference graph notices first.
        MethodInfo free = Overload(typeof(XmlReader), typeof(Action));

        foreach (Type type in free.GetParameters().Select(parameter => parameter.ParameterType)
            .Append(free.ReturnType))
        {
            type.Assembly.GetName().Name.ShouldNotBe("Rendlio.Report", type.FullName);
        }

        // Self-check: an assertion that held because nothing in this type ever names a report
        // type would prove nothing about the overload.
        Overload(typeof(XmlReader), typeof(ReportBuilder), typeof(string))
            .GetParameters()
            .ShouldContain(parameter => parameter.ParameterType.Assembly.GetName().Name == "Rendlio.Report");
    }

    [Fact]
    public void No_compat_report_type_hides_in_a_generic_argument_of_the_overload()
    {
        // The check above reads each signature type's OWN assembly, and that is one level short of
        // where the helpful mutation lands. `Action<T>` is declared in the runtime, so a callback
        // widened to `Action<ReportBuilder>` — "while you are here, hand the caller what you would
        // have recorded" — presents a parameter type whose assembly is the runtime's and sails
        // straight past a one-level read, while binding it in a caller that must not reach a
        // compat report emits exactly the assembly reference the HRN namespace's guarantee is
        // about. What makes the overload takeable is that NO type it names, at any depth, is
        // Rendlio.Report's.
        MethodInfo free = Overload(typeof(XmlReader), typeof(Action));

        // A ShouldNotContain over an empty walk passes without reading anything, so the walk is
        // pinned to the signature it is supposed to have covered before it is asked a question.
        SignatureTypes(free).ShouldBe([typeof(XmlReader), typeof(Action), typeof(XmlReader)]);

        SignatureTypes(free).ShouldNotContain(
            type => type.Assembly.GetName().Name == "Rendlio.Report",
            "The report-free overload's signature reaches a compat-report type. A caller that "
                + "binds it takes a Rendlio.Report assembly reference with it, which is the one "
                + "thing this overload exists to avoid.");

        // Self-check, and the demonstration that the depth is the whole point: the walk finds a
        // report type buried in a generic argument, and the shallow reading of the same type does
        // not. Without the second line this test could be passing because it walks nothing.
        Unwrap(typeof(Action<ReportBuilder>))
            .ShouldContain(type => type.Assembly.GetName().Name == "Rendlio.Report");
        typeof(Action<ReportBuilder>).Assembly.GetName().Name.ShouldNotBe(
            "Rendlio.Report",
            "Action<T> belongs to the runtime, which is why a one-level check cannot see this.");
    }

    [Fact]
    public void The_factory_rejects_null_arguments()
    {
        using var stream = new MemoryStream("<a/>"u8.ToArray());
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader inner = GuardedXml.CreateReader(stream, governor, "part.xml");

        // Named rather than merely typed: both arguments are rejected by the same helper on the
        // same line of the same factory, so an assertion on the exception type alone cannot tell
        // the two refusals apart, and the name is what a consumer reads off the throw.
        Should.Throw<ArgumentNullException>(() => AlternateContent.CreateReader(null!, () => { }))
            .ParamName.ShouldBe("inner");
        Should.Throw<ArgumentNullException>(() => AlternateContent.CreateReader(inner, (Action)null!))
            .ParamName.ShouldBe("onSkipped");
    }

    [Fact]
    public void An_exception_out_of_the_callback_surfaces_rather_than_being_swallowed()
    {
        // A measuring apparatus that throws from its own accounting has a defect; discovering it
        // as a missing region hours later would be worse than the throw.
        Should.Throw<InvalidOperationException>(() => Read(
            Wrap("""<mc:Choice Requires="un"><a/></mc:Choice>"""),
            () => throw new InvalidOperationException("accounting"),
            static _ => { }));
    }

    [Fact]
    public void The_filter_disposes_the_reader_it_wrapped()
    {
        using var stream = new MemoryStream("<a/>"u8.ToArray());
        using ResourceGovernor governor = GuardedRun.Governor();

        // The `using` on the wrapped reader is the one thing this test does not mean — ownership
        // belongs to the filter. It is here because XmlReader.Dispose is idempotent and CA2000
        // reads a bare local as a leak; the assertion still runs before the second claim.
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");

        AlternateContent.CreateReader(guarded, () => { }).Dispose();

        guarded.ReadState.ShouldBe(ReadState.Closed, "The overload documents that it takes ownership.");
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void The_describing_overload_resolves_exactly_as_the_bare_one_does(string xml)
    {
        // Carrying what a skip required must not change which branch is taken or where the
        // callback lands, or the two report-free forms measure different workbooks — the same
        // property the theory above holds the report-free side to against the reporting one.
        Walk bare = ReportFree(xml);
        Walk describing = Describing(xml);

        describing.Elements.ShouldBe(bare.Elements, xml);
        describing.Text.ShouldBe(bare.Text, xml);
        describing.Ignorable.ShouldBe(bare.Ignorable, xml);
        describing.Skips.ShouldBe(
            bare.Skips,
            "The describing callback fires on a different set of elements from the bare one, so "
                + "one of the two report-free forms is counting a skip the other does not see.");
    }

    [Fact]
    public void The_record_names_the_namespaces_the_skipped_elements_losing_choices_required()
    {
        SkippedAlternateContent skip = SkippedElements(RootOpen + """
            <mc:AlternateContent>
              <mc:Choice Requires="un un2"><a/></mc:Choice>
              <mc:Choice Requires="un2"><b/></mc:Choice>
            </mc:AlternateContent>
            """ + "</root>").ShouldHaveSingleItem();

        // Both branches, not just the first: the element is skipped because EVERY branch failed,
        // so what it required is the union and a reading that stopped at the first one would
        // under-describe every multi-branch wrapper.
        //
        // Document order rather than sorted, and no repeat of un2 across the two branches. The
        // two namespaces are chosen so those are different answers: AlsoUnknown sorts first and
        // is declared and required second.
        skip.RequiredNamespaces.ShouldBe([Unknown, AlsoUnknown]);
        skip.UnresolvedPrefixes.ShouldBeEmpty();
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void A_losing_branch_contributes_the_understood_namespaces_it_named_as_well()
    {
        SkippedAlternateContent skip = SkippedElements(RootOpen
            + """<mc:AlternateContent><mc:Choice Requires="mc un"><a/></mc:Choice></mc:AlternateContent>"""
            + "</root>").ShouldHaveSingleItem();

        // The shape that decides how this member has to be read, and it is not exotic: a branch
        // loses when ANY ONE of its prefixes is unknown, so a Requires naming an understood
        // namespace beside an unknown one loses with both. Three of the five members of
        // OoxmlNamespaces.Understood are declared on essentially every part, so mixed values are
        // ordinary input rather than a corner.
        //
        // The record names both, because both are what the element said. It does not name "what
        // the element needed that this engine cannot give", which is a different question and a
        // derived one — OoxmlNamespaces.Understood is public, so a consumer that wants that
        // question answered subtracts the set itself and can see it doing so.
        skip.RequiredNamespaces.ShouldBe([Mc, Unknown]);
        skip.RequiredNamespaces.ShouldContain(
            namespaceUri => OoxmlNamespaces.Understood.Contains(namespaceUri),
            "RequiredNamespaces is now filtered to what the engine does not understand. That is a "
                + "reading of what a skip required rather than a record of it, and FS-01 §2.3 "
                + "states no rule this record may apply — see the paragraph it added. If the "
                + "filter is wanted, §2.3 says so first and this member's own doc follows.");
        skip.UnresolvedPrefixes.ShouldBeEmpty();
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void A_requires_prefix_that_binds_to_nothing_is_reported_rather_than_passed_over()
    {
        SkippedAlternateContent skip = SkippedElements(RootOpen
            + """<mc:AlternateContent><mc:Choice Requires="un ghost"><a/></mc:Choice></mc:AlternateContent>"""
            + "</root>").ShouldHaveSingleItem();

        // A prefix no declaration in scope binds has no namespace to name, and leaving it out of
        // the record would present this element as having required `un` alone — which a consumer
        // asking "was everything this element needed declared ignorable?" could then answer yes
        // to, over content whose requirement nobody knows.
        skip.RequiredNamespaces.ShouldBe([Unknown]);
        skip.UnresolvedPrefixes.ShouldBe(["ghost"]);

        // Still fully stated: the element said what it needed, and this reader could not resolve
        // it. That is a different fact from the element having said nothing.
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void A_choice_with_no_requires_leaves_the_requirements_not_fully_stated()
    {
        // Two branches, the stating one second, because a record that assigned rather than
        // accumulated this flag would be corrected by the branch that follows and would report a
        // wrapper nobody can describe as one that asked only for `un`.
        SkippedAlternateContent skip = SkippedElements(RootOpen + """
            <mc:AlternateContent>
              <mc:Choice><a/></mc:Choice>
              <mc:Choice Requires="un"><b/></mc:Choice>
            </mc:AlternateContent>
            """ + "</root>").ShouldHaveSingleItem();

        skip.RequiredNamespaces.ShouldBe([Unknown]);
        skip.RequirementsFullyStated.ShouldBeFalse(
            "An mc:Choice with no @Requires states no requirement to read (FS-01 OPEN-16), so "
                + "the namespaces beside it are not the whole of what was skipped.");
    }

    [Fact]
    public void A_child_that_is_not_a_choice_leaves_the_requirements_not_fully_stated()
    {
        // Same accumulation question, over the other shape ECMA-376 Part 3's Choice+ Fallback?
        // content model excludes: a child there is no @Requires to read anywhere on.
        SkippedAlternateContent skip = SkippedElements(RootOpen + """
            <mc:AlternateContent>
              <foreign>content</foreign>
              <mc:Choice Requires="un"><b/></mc:Choice>
            </mc:AlternateContent>
            """ + "</root>").ShouldHaveSingleItem();

        skip.RequiredNamespaces.ShouldBe([Unknown]);
        skip.RequirementsFullyStated.ShouldBeFalse(
            "Markup that is not an mc:Choice was skipped with the wrapper, and nothing on it "
                + "says what it needed.");
    }

    [Fact]
    public void An_empty_wrapper_is_skipped_having_required_nothing()
    {
        SkippedAlternateContent skip = SkippedElements(RootOpen + "<mc:AlternateContent/></root>")
            .ShouldHaveSingleItem();

        // The one skip that genuinely cost nothing, and it has to be distinguishable from the
        // ones above by the record alone: no content was inside it to need anything.
        skip.RequiredNamespaces.ShouldBeEmpty();
        skip.UnresolvedPrefixes.ShouldBeEmpty();
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void A_requires_value_separated_by_a_tab_names_two_namespaces_and_no_unresolved_prefix()
    {
        // The description's half of the claim `AlternateContent.SplitRequires` exists to make:
        // that the branch selection and the skip description can never disagree about what a
        // value asked for. Its doc-comment names the divergence it prevents — "one splitting on
        // spaces alone and the other on all whitespace would differ on exactly the tab-separated
        // value that would then be reported as one unresolvable prefix" — and until this test
        // and its sibling in AlternateContentTests, nothing in the tree had a @Requires
        // containing anything but spaces, so the narrowing was invisible to the whole suite.
        //
        // What the mutation produces here is not a near-miss: UnresolvedPrefixes gains the
        // uninterpretable "un\tun2" and RequiredNamespaces goes EMPTY, so a consumer asking "was
        // everything this element required declared ignorable?" is answered over a requirement
        // that names nothing.
        //
        // `&#9;` rather than a literal tab, because XML 1.0 §3.3.3 normalises literal whitespace
        // in an attribute value to a space and appends a character reference as itself. A part
        // written with a real tab therefore cannot reach this code path, and one written with the
        // reference can.
        SkippedAlternateContent skip = SkippedElements(RootOpen
            + """<mc:AlternateContent><mc:Choice Requires="un&#9;un2"><a/></mc:Choice></mc:AlternateContent>"""
            + "</root>").ShouldHaveSingleItem();

        skip.RequiredNamespaces.ShouldBe([Unknown, AlsoUnknown]);
        skip.UnresolvedPrefixes.ShouldBeEmpty(
            "A tab separates two prefixes, so neither of them is the unbindable string that a "
                + "space-only split would report here.");
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void One_skips_requirements_do_not_leak_into_the_next_skips_record()
    {
        // Each record describes ONE element, which is the whole basis on which a caller may
        // attribute a skip to the part it was in. The gather is per-wrapper scratch held in
        // locals for exactly this reason, and a field — the ordinary way to write the same
        // thing — would accumulate across the part while passing every other assertion in this
        // file: the two-wrapper document above requires `un` in both of its wrappers, so a
        // leaking union is indistinguishable from a correct one there.
        //
        // Both members that accumulate are checked, because they leak differently. `required`
        // would grow; `fullyStated` is `&=`-ed and would be sticky, so the FIRST wrapper's
        // unstated branch would mark every later skip in the part unstated too — and
        // RequirementsFullyStated is the member the OPEN-26 consumer reads first, to reject a
        // skip no subset rule can be applied to. A sticky false rejects the rest of the part.
        List<SkippedAlternateContent> skips = SkippedElements(RootOpen + """
            <mc:AlternateContent>
              <mc:Choice><a/></mc:Choice>
              <mc:Choice Requires="un"><b/></mc:Choice>
            </mc:AlternateContent>
            <mc:AlternateContent>
              <mc:Choice Requires="un2"><c/></mc:Choice>
            </mc:AlternateContent>
            """ + "</root>");

        skips.Count.ShouldBe(2);

        skips[0].RequiredNamespaces.ShouldBe([Unknown]);
        skips[0].RequirementsFullyStated.ShouldBeFalse();

        skips[1].RequiredNamespaces.ShouldBe(
            [AlsoUnknown],
            "The second wrapper required only what its own branch named.");
        skips[1].RequirementsFullyStated.ShouldBeTrue(
            "Every branch of the second wrapper stated a requirement. The unstated one belongs "
                + "to the wrapper before it.");
    }

    [Fact]
    public void A_prefix_is_resolved_in_the_scope_of_the_branch_that_named_it()
    {
        // FS-01 §2.3's new paragraph and the <param> doc both say "resolved in the scope of the
        // branch that named them", and that wording is load-bearing rather than decorative: a
        // namespace declaration on an mc:Choice is in scope for its own @Requires, and the
        // prefix may be one the part root already bound to something else. Resolving against the
        // wrapper's scope instead — the shape any implementation that captured a resolver before
        // descending would have — reads a requirement the element did not state.
        //
        // The rebinding form is used because it is the only one that tells the two scopes apart:
        // a prefix declared only on the branch would come back unresolved under the mutation
        // (visible), while a REBOUND one comes back resolved to the wrong namespace, which is
        // the answer a consumer cannot tell from a right one.
        const string ReboundOnBranch = "http://example.invalid/rebound-on-the-branch";

        SkippedAlternateContent skip = SkippedElements(RootOpen
            + $"""<mc:AlternateContent><mc:Choice Requires="un2" xmlns:un2="{ReboundOnBranch}"><a/></mc:Choice></mc:AlternateContent>"""
            + "</root>").ShouldHaveSingleItem();

        skip.RequiredNamespaces.ShouldBe(
            [ReboundOnBranch],
            $"The root binds un2 to {AlsoUnknown}; the branch rebinds it, and the branch's "
                + "binding is the one its own @Requires names.");
        skip.UnresolvedPrefixes.ShouldBeEmpty();
        skip.RequirementsFullyStated.ShouldBeTrue();
    }

    [Fact]
    public void Each_skip_carries_the_ignorable_union_as_it_stood_when_the_element_was_skipped()
    {
        // Two skips with a widening mc:Ignorable between them, which pins three things at once:
        // that the set is a snapshot rather than a live view of the filter's own, that it is
        // ordered rather than a hash set's enumeration (FS-00 §3 R4), and — because the first
        // skip does NOT see the second declaration — that the callback fires where the element
        // is and not at the end of the part.
        List<SkippedAlternateContent> skips = SkippedElements(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}" xmlns:un2="{AlsoUnknown}" mc:Ignorable="un">"""
            + """<mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent>"""
            + """<wider mc:Ignorable="un2">"""
            + """<mc:AlternateContent><mc:Choice Requires="un"><b/></mc:Choice></mc:AlternateContent>"""
            + "</wider></root>");

        skips.Count.ShouldBe(2);
        skips[0].IgnorableNamespaces.ShouldBe([Unknown]);

        // Ordinal, so AlsoUnknown comes first — it was declared ignorable second, so insertion
        // order and sorted order are different answers here.
        skips[1].IgnorableNamespaces.ShouldBe([AlsoUnknown, Unknown]);
    }

    [Fact]
    public void A_tab_separated_ignorable_declaration_contributes_both_of_its_namespaces()
    {
        // The record's OTHER operand, and its own split: `mc:Ignorable` is divided by
        // CaptureIgnorable rather than by AlternateContent.SplitRequires, so narrowing that
        // second site to ' ' is a separate mutation from the @Requires one and needs a separate
        // pin. The existing coverage of a multi-prefix declaration
        // (AlternateContentTests.Ignorable_namespaces_are_recorded_and_never_warned_about) is
        // space-separated, so the narrowing survives it.
        //
        // The split is older than this record; what is new is that the union is now published,
        // where a missing member is one half of the subset question FS-13 OPEN-26 puts to it —
        // and a short IgnorableNamespaces answers that question the wrong way round for content
        // the producer did say could be ignored.
        SkippedAlternateContent skip = SkippedElements(
            $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:un="{Unknown}" xmlns:un2="{AlsoUnknown}" mc:Ignorable="un&#9;un2">"""
            + """<mc:AlternateContent><mc:Choice Requires="un"><a/></mc:Choice></mc:AlternateContent>"""
            + "</root>").ShouldHaveSingleItem();

        skip.IgnorableNamespaces.ShouldBe(
            [AlsoUnknown, Unknown],
            "A tab separates two prefixes here exactly as a space would, and both were declared "
                + "ignorable. Ordinal order, so the one declared second sorts first.");
    }

    [Fact]
    public void The_describing_factory_rejects_null_arguments()
    {
        using var stream = new MemoryStream("<a/>"u8.ToArray());
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader inner = GuardedXml.CreateReader(stream, governor, "part.xml");

        Should.Throw<ArgumentNullException>(
                () => AlternateContent.CreateReader(null!, static (SkippedAlternateContent _) => { }))
            .ParamName.ShouldBe("inner");
        Should.Throw<ArgumentNullException>(
                () => AlternateContent.CreateReader(inner, (Action<SkippedAlternateContent>)null!))
            .ParamName.ShouldBe("onSkipped");
    }

    [Fact]
    public void No_compat_report_type_hides_in_the_describing_overload_or_in_what_it_hands_over()
    {
        // The same guarantee as the two above, over the overload whose callback carries a
        // payload — which is the shape they warned about. A payload is where "while you are
        // here, hand the caller what you would have recorded" actually lands.
        MethodInfo describing = Overload(typeof(XmlReader), typeof(Action<SkippedAlternateContent>));

        SignatureTypes(describing).ShouldBe(
            [typeof(XmlReader), typeof(Action<SkippedAlternateContent>), typeof(SkippedAlternateContent), typeof(XmlReader)]);
        SignatureTypes(describing).ShouldNotContain(
            type => type.Assembly.GetName().Name == "Rendlio.Report",
            "The describing overload's signature reaches a compat-report type.");

        // And one level past the signature, because the payload is this project's own type: a
        // member added to it typed ReportBuilder presents a signature whose every type is
        // Rendlio.Ooxml's or the runtime's, and puts the reference in the consumer that reads it.
        IReadOnlyList<Type> payload =
        [
            .. typeof(SkippedAlternateContent)
                .GetProperties()
                .SelectMany(property => Unwrap(property.PropertyType)),
        ];

        payload.ShouldNotBeEmpty("A walk over no property cannot fail the assertion below.");
        payload.ShouldNotContain(
            type => type.Assembly.GetName().Name == "Rendlio.Report",
            "SkippedAlternateContent names a compat-report type. A caller that reads it takes a "
                + "Rendlio.Report assembly reference with it, which is the one thing the "
                + "report-free overloads exist to avoid.");
    }

    /// <summary>
    /// Every type <paramref name="method"/>'s signature names — parameters and return — each one
    /// unwrapped through its generic arguments and element types rather than read at face value.
    /// </summary>
    private static IReadOnlyList<Type> SignatureTypes(MethodInfo method) =>
        [.. method.GetParameters()
            .Select(parameter => parameter.ParameterType)
            .Append(method.ReturnType)
            .SelectMany(Unwrap)];

    private static IEnumerable<Type> Unwrap(Type type)
    {
        yield return type;

        if (type.HasElementType && type.GetElementType() is Type element)
        {
            foreach (Type inner in Unwrap(element))
            {
                yield return inner;
            }
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            foreach (Type inner in Unwrap(argument))
            {
                yield return inner;
            }
        }
    }

    private static MethodInfo Overload(params Type[] parameters) =>
        typeof(AlternateContent).GetMethod(
            nameof(AlternateContent.CreateReader),
            BindingFlags.Public | BindingFlags.Static,
            parameters)
        ?? throw new InvalidOperationException(
            $"AlternateContent.CreateReader({string.Join(", ", parameters.Select(type => type.Name))}) is gone.");

    /// <summary>An <c>mc:AlternateContent</c> holding <paramref name="branches"/>, inside a root.</summary>
    private static string Wrap(string branches) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}" xmlns:x14ac="{OoxmlNamespaces.SpreadsheetMlAc}" xmlns:un="{Unknown}"><mc:AlternateContent>{branches}</mc:AlternateContent></root>""";

    private static Walk Reporting(string xml)
    {
        var report = new ReportBuilder(ParseWarnings.Messages);

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using AlternateContentReader filtered = AlternateContent.Create(guarded, report, "part.xml");

        (IReadOnlyList<string> elements, string text, IReadOnlyList<string> ignorable) = Drain(filtered);

        return new Walk(
            elements,
            text,
            ignorable,
            GraphRun.Seal(report).Features
                .Where(static entry => string.Equals(
                    entry.Id,
                    Features.F_PARSE_McCompat,
                    StringComparison.Ordinal))
                .Sum(static entry => entry.Count));
    }

    /// <summary>The same walk through the overload whose callback describes each skip.</summary>
    private static Walk Describing(string xml)
    {
        int skips = 0;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using AlternateContentReader filtered =
            AlternateContent.Create(guarded, (SkippedAlternateContent _) => skips++);

        (IReadOnlyList<string> elements, string text, IReadOnlyList<string> ignorable) = Drain(filtered);

        return new Walk(elements, text, ignorable, skips);
    }

    /// <summary>Every element <paramref name="xml"/> has skipped, in the order the filter reported them.</summary>
    private static List<SkippedAlternateContent> SkippedElements(string xml)
    {
        List<SkippedAlternateContent> skipped = [];

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using XmlReader filtered = AlternateContent.CreateReader(guarded, skipped.Add);

        while (filtered.Read())
        {
            // The part is read to the end; what is collected is the callbacks, not the nodes.
        }

        return skipped;
    }

    private static Walk ReportFree(string xml)
    {
        int skips = 0;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using AlternateContentReader filtered = AlternateContent.Create(guarded, () => skips++);

        (IReadOnlyList<string> elements, string text, IReadOnlyList<string> ignorable) = Drain(filtered);

        return new Walk(elements, text, ignorable, skips);
    }

    /// <summary>Reads <paramref name="xml"/> to the end, calling back on every node and every skip.</summary>
    private static void Read(string xml, Action onSkipped, Action<XmlReader> onElement)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using ResourceGovernor governor = GuardedRun.Governor();
        using XmlReader guarded = GuardedXml.CreateReader(stream, governor, "part.xml");
        using XmlReader filtered = AlternateContent.CreateReader(guarded, onSkipped);

        while (filtered.Read())
        {
            if (filtered.NodeType == XmlNodeType.Element)
            {
                onElement(filtered);
            }
        }
    }

    private static (IReadOnlyList<string> Elements, string Text, IReadOnlyList<string> Ignorable) Drain(
        AlternateContentReader filtered)
    {
        var elements = new List<string>();
        var text = new StringBuilder();

        while (filtered.Read())
        {
            switch (filtered.NodeType)
            {
                case XmlNodeType.Element:
                    elements.Add(filtered.LocalName + "@" + filtered.Depth.ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case XmlNodeType.Text:
                    text.Append(filtered.Value);
                    break;
                default:
                    break;
            }
        }

        return (elements, text.ToString(), [.. filtered.IgnorableNamespaces.Order(StringComparer.Ordinal)]);
    }
}
