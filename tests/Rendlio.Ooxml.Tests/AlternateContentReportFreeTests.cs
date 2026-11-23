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

    /// <summary>What one pass through a filter saw.</summary>
    /// <param name="Elements">Each element's local name and the depth it arrived at.</param>
    /// <param name="Text">Every text node, concatenated.</param>
    /// <param name="Ignorable">The part's <c>mc:Ignorable</c> union.</param>
    /// <param name="Skips">
    /// How many elements were skipped — W1029 occurrences on the reporting side, callbacks on the
    /// report-free one. The two are the same number or the report-free caller is measuring
    /// something the engine is not.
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

        // Neither an understood Choice nor a Fallback — the skip that is W1029.
        Wrap("""<mc:Choice Requires="un"><a>choice</a></mc:Choice>"""),

        // The same skip with nothing at all inside it.
        $"""<?xml version="1.0" encoding="UTF-8"?><root xmlns="{Main}" xmlns:mc="{Mc}"><mc:AlternateContent/></root>""",

        // An empty winner contributes nothing and still suppresses what follows it.
        Wrap("""<mc:Choice Requires="x14ac"/><mc:Fallback><b>fallback</b></mc:Fallback>"""),

        // A Choice with no @Requires does not win (FS-01 OPEN-16).
        Wrap("""<mc:Choice><a>choice</a></mc:Choice><mc:Fallback><b>fallback</b></mc:Fallback>"""),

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
            "The callback fires exactly where W1029 does, or a caller with no compat report "
                + "cannot tell that content was dropped.");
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
        // part instead of once per element would agree with W1029 everywhere the theory looks.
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
            GraphRun.Seal(report).Warnings.Count(warning => string.Equals(
                warning.Code,
                ParseWarnings.AlternateContentSkipped,
                StringComparison.Ordinal)));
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
