using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §13's sketch, read as the specification it is, against the surface that now implements it.
/// </summary>
/// <remarks>
/// <para>
/// §13 is the one section of FS-03 that is C# rather than prose, and every other child of this front
/// codes against it: grid metrics fills a <see cref="SheetGrid"/>, §5 produces a
/// <see cref="ResolvedPageSetup"/>, §6.3 emits <see cref="PageSlice"/>s, §12 assembles a
/// <see cref="LayoutResult"/>. Those children land in parallel, so a member renamed or reordered
/// here is not a refactor — it is several children compiling against a contract the document no
/// longer states, and nothing else in the build would notice.
/// </para>
/// <para>
/// So the document is the oracle. The sketch is parsed out of FS-03 and compared, member by member
/// and in order, against what reflection reports about the compiled types. It fails in both
/// directions on purpose: a renamed member fails here, and so does an FS edit that renames one
/// without the code following.
/// </para>
/// </remarks>
public sealed class Fs03SeamContractTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";
    private const string Fs00 = "docs/FS/FS-00-architecture.md";
    private const string LayoutProject = "src/Rendlio.Layout/Rendlio.Layout.csproj";
    private const string LayoutSources = "src/Rendlio.Layout";

    /// <summary>The heading §13's sketch opens with.</summary>
    private const string SketchHeading = "## 13. Data structures (sketch)";

    /// <summary>The next heading, which bounds it.</summary>
    private const string AfterSketch = "## 14. ";

    /// <summary>
    /// A positional record declaration of the sketch. The parameter list is <c>[^)]*</c> because no
    /// type in §13 carries a parenthesis, and because a negated class matches newlines — three of
    /// the declarations wrap across lines.
    /// </summary>
    private static readonly Regex SketchRecord = new(
        @"public sealed record (?<name>[A-Za-z][A-Za-z0-9]*)\((?<params>[^)]*)\);",
        RegexOptions.None);

    /// <summary>An enum declaration of the sketch, members and all.</summary>
    private static readonly Regex SketchEnum = new(
        @"public enum (?<name>[A-Za-z][A-Za-z0-9]*)\s*\{(?<members>[^}]*)\}",
        RegexOptions.None);

    /// <summary>§13's one interface member.</summary>
    private static readonly Regex SketchLayoutMethod = new(
        @"(?<returns>[A-Za-z][A-Za-z0-9]*) Layout\((?<params>[^)]*)\);",
        RegexOptions.None);

    /// <summary>
    /// §13.1's probe entry point. The return type carries a generic argument, so the group is not
    /// the bare identifier <see cref="SketchLayoutMethod"/>'s is.
    /// </summary>
    private static readonly Regex SketchProbeMethod = new(
        @"(?<returns>IReadOnlyList<[A-Za-z][A-Za-z0-9]*>) Pages\((?<params>[^)]*)\);",
        RegexOptions.None);

    /// <summary>
    /// Ways a module could reach an ambient value, none of which FS-03 §1's "pure function of
    /// (model, options)" admits. RENDLIO001/002 are the build-time half and they name three APIs
    /// exhaustively by design; this list covers the neighbours that are not on it.
    /// <para>
    /// It is matched against whole source files, comments included, so a source file that wants to
    /// discuss one of these describes it rather than spelling it — the same trap
    /// <c>Rendlio.NumberFormats.csproj</c>'s own header warns about from the other side.
    /// </para>
    /// </summary>
    private static readonly string[] AmbientReads =
    [
        "DateTime.Now",
        "DateTime.UtcNow",
        "DateTimeOffset.Now",
        "DateTimeOffset.UtcNow",
        "Guid.NewGuid",
        "new Random",
        "Random.Shared",
        "GetEnvironmentVariable",
        "CultureInfo.CurrentCulture",
    ];

    /// <summary>Projects downstream of LAYOUT in FS-00 §4's pipeline order — stage 7 and later.</summary>
    private static readonly string[] Downstream =
    [
        "Rendlio.Render.Pdf",
        "Rendlio.Render.Png",
        "Rendlio.Engine",
        "Rendlio.Cli",
    ];

    /// <summary>The projects §13's own signatures name a type from.</summary>
    private static readonly string[] Upstream =
    [
        "Rendlio.Ir",
        "Rendlio.Model",
        "Rendlio.NumberFormats",
        "Rendlio.Report",
    ];

    /// <summary>The types §13 declares as positional records, and the compiled counterparts.</summary>
    private static readonly (string Name, Type Type)[] SketchedRecords =
    [
        (nameof(ColMetric), typeof(ColMetric)),
        (nameof(RowMetric), typeof(RowMetric)),
        (nameof(SheetGrid), typeof(SheetGrid)),
        (nameof(ResolvedPageSetup), typeof(ResolvedPageSetup)),
        (nameof(MarginsPt), typeof(MarginsPt)),
        (nameof(PageSlice), typeof(PageSlice)),
        (nameof(LayoutResult), typeof(LayoutResult)),
        (nameof(SheetPageMap), typeof(SheetPageMap)),

        // §13.1's probe record, last because the sketch prints it last: this list is compared
        // against the document in document order, not by name.
        (nameof(ProbePage), typeof(ProbePage)),
    ];

    /// <summary>The types §13 declares as enums.</summary>
    private static readonly (string Name, Type Type)[] SketchedEnums =
    [
        (nameof(PageOrder), typeof(PageOrder)),
        (nameof(ErrorDisplay), typeof(ErrorDisplay)),
    ];

    [Fact]
    public void Section_13_declares_exactly_the_types_this_module_publishes()
    {
        // Read before anything is compared against it. A sketch block that stopped being found — a
        // renamed heading, a fenced block turned into prose — would make every comparison below
        // pass over an empty match set, which is the one failure these tests cannot afford.
        string sketch = Sketch();

        SketchRecord.Matches(sketch).Select(static match => match.Groups["name"].Value)
            .ShouldBe(SketchedRecords.Select(static sketched => sketched.Name));
        SketchEnum.Matches(sketch).Select(static match => match.Groups["name"].Value)
            .ShouldBe(SketchedEnums.Select(static sketched => sketched.Name));
        Regex.Count(sketch, @"public interface ILayoutEngine\b", RegexOptions.None).ShouldBe(1);
    }

    [Fact]
    public void Every_sketched_record_carries_the_members_section_13_prints_in_that_order()
    {
        // Order matters as much as the names do: these are positional records, so the whole front
        // constructs them by position and a reordered pair of same-typed members — PaperWPt and
        // PaperHPt, R1 and R2 — compiles clean and transposes a page.
        var sketched = SketchRecord.Matches(Sketch())
            .ToDictionary(
                static match => match.Groups["name"].Value,
                static match => match.Groups["params"].Value,
                StringComparer.Ordinal);

        foreach ((string name, Type type) in SketchedRecords)
        {
            ConstructorInfo primary = type.GetConstructors().ShouldHaveSingleItem();

            primary.GetParameters()
                .Select(static parameter => $"{CSharpName(parameter.ParameterType)} {parameter.Name}")
                .ShouldBe(Parameters(sketched[name]), customMessage: name);
        }
    }

    [Fact]
    public void Every_sketched_enum_carries_the_members_section_13_prints_in_that_order()
    {
        // Value order is load-bearing for both of them, and in the same way: the format's own
        // default is the FIRST member (§6.4's downThenOver, §5.5's displayed), so `default` has to
        // be the schema default. Reordering the members would silently change what an
        // unset-in-the-file page setup means.
        var sketched = SketchEnum.Matches(Sketch())
            .ToDictionary(
                static match => match.Groups["name"].Value,
                static match => match.Groups["members"].Value,
                StringComparer.Ordinal);

        foreach ((string name, Type type) in SketchedEnums)
        {
            string[] names = Enum.GetNames(type);

            names.ShouldBe(
                sketched[name].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                customMessage: name);

            // Enum.GetNames orders by value, so agreeing with the document's order only pins the
            // sequence if the values are the dense 0..n-1 the declarations imply.
            Enum.GetValuesAsUnderlyingType(type).Cast<int>()
                .ShouldBe(Enumerable.Range(0, names.Length), customMessage: name);
        }
    }

    [Fact]
    public void ILayoutEngines_one_member_is_the_signature_section_13_prints()
    {
        // The single seam every consumer of this module calls. FS-03 §1 makes it a pure function of
        // (model, options) with the report threaded in — three parameters, in that order — so a
        // fourth appearing, or the ReportBuilder turning into a return value, is a change to the
        // reporting contract of FS-00 §3 R2 and not a signature tidy-up.
        Match sketched = SketchLayoutMethod.Match(Sketch());
        sketched.Success.ShouldBeTrue();

        MethodInfo layout = typeof(ILayoutEngine).GetMethods().ShouldHaveSingleItem();

        layout.Name.ShouldBe("Layout");
        CSharpName(layout.ReturnType).ShouldBe(sketched.Groups["returns"].Value);
        layout.GetParameters()
            .Select(static parameter => $"{CSharpName(parameter.ParameterType)} {parameter.Name}")
            .ShouldBe(Parameters(sketched.Groups["params"].Value));
    }

    [Fact]
    public void The_probe_entry_point_is_the_signature_section_13_1_prints()
    {
        // §13.1's route is published beside the interface, not on it, and the distinction is the
        // decision rather than a detail of where it was convenient to put it: the interface above is
        // the conversion seam and the test before this one holds it to one member. So the sketch
        // prints a second declaration, and this is the double entry for it.
        Match sketched = SketchProbeMethod.Match(Sketch());
        sketched.Success.ShouldBeTrue();

        MethodInfo probe = typeof(LayoutProbe).GetMethod(nameof(LayoutProbe.Pages)).ShouldNotBeNull();

        CSharpName(probe.ReturnType).ShouldBe(sketched.Groups["returns"].Value);
        probe.GetParameters()
            .Select(static parameter => $"{CSharpName(parameter.ParameterType)} {parameter.Name}")
            .ShouldBe(Parameters(sketched.Groups["params"].Value));
    }

    [Fact]
    public void Nothing_a_caller_of_the_probe_route_has_to_name_comes_from_Rendlio_Report()
    {
        // §13.1's "a report-free signature is not by itself a reachable route". RE-1073 review round
        // 1 measured the gap this test now closes: the first version of the probe took no
        // ReportBuilder and was still unreachable from tests/Rendlio.Harness.Cli, because COMPOSING
        // the call needed a LayoutInputs, whose Fonts and Shaper each have one public constructor
        // taking a ReportBuilder and whose NormalFace comes from a Resolve overload taking a
        // ReportLocation. So asserting the parameter list alone is what let that through, and the
        // two halves below are what a call site actually has to name.
        string report = typeof(ReportBuilder).Assembly.GetName().Name.ShouldNotBeNull();
        MethodInfo probe = typeof(LayoutProbe).GetMethod(nameof(LayoutProbe.Pages)).ShouldNotBeNull();

        // Half 1 — no instance to construct. A static entry point on a static class cannot drag a
        // constructor's parameter types into the call site, which is exactly how the LayoutInputs
        // chain reached Rendlio.Report.
        probe.IsStatic.ShouldBeTrue(nameof(LayoutProbe.Pages));
        typeof(LayoutProbe).IsAbstract.ShouldBeTrue(nameof(LayoutProbe));
        typeof(LayoutProbe).IsSealed.ShouldBeTrue(nameof(LayoutProbe));
        typeof(LayoutProbe).GetConstructors().ShouldBeEmpty();

        // Half 2 — no parameter, and no return member, is a compat-report type. The return walk is
        // one level deep because ProbePage's own members are the only thing a consumer reads off it,
        // and Fs03SeamContractTests' record census pins what those are.
        foreach (ParameterInfo parameter in probe.GetParameters())
        {
            parameter.ParameterType.Assembly.GetName().Name.ShouldNotBe(report, parameter.Name);
        }

        foreach (ParameterInfo member in typeof(ProbePage).GetConstructors().ShouldHaveSingleItem().GetParameters())
        {
            member.ParameterType.Assembly.GetName().Name.ShouldNotBe(report, member.Name);
        }

        // Self-check: the assertions above pass over a type that names Rendlio.Report nowhere, so
        // the one entry point that DOES take a builder is the control. Without it, a probe route
        // that had quietly become report-taking would still satisfy this test if the reflection
        // above had stopped finding anything.
        typeof(ILayoutEngine).GetMethods().ShouldHaveSingleItem()
            .GetParameters()
            .Select(static parameter => parameter.ParameterType.Assembly.GetName().Name)
            .ShouldContain(report);
    }


    [Fact]
    public void HeaderFooterSpec_exists_because_section_13_references_it_and_section_11_1_defines_it()
    {
        // The one type in this seam that §13 uses without declaring: ResolvedPageSetup's last member
        // is a HeaderFooterSpec and nothing in the sketch says what one holds. §11.1 does — six
        // section strings and four attributes whose defaults are not the schema's zero — so that is
        // where its shape comes from, and this is the double entry between the two.
        string sketch = Sketch();

        sketch.ShouldContain($"{nameof(HeaderFooterSpec)} {nameof(ResolvedPageSetup.Hf)});");
        SketchRecord.Matches(sketch).Select(static match => match.Groups["name"].Value)
            .ShouldNotContain(nameof(HeaderFooterSpec));

        string section = Section(RepoPaths.Text(Fs03), "### 11.1 ", "### 11.2 ");
        foreach (string element in (string[])
            ["oddHeader", "oddFooter", "evenHeader", "evenFooter", "firstHeader", "firstFooter"])
        {
            section.ShouldContain("`" + element + "`", customMessage: element);
        }

        foreach (string attribute in (string[])
            ["differentFirst", "differentOddEven", "scaleWithDoc", "alignWithMargins"])
        {
            section.ShouldContain("`" + attribute + "`", customMessage: attribute);
        }

        // Six strings then four flags, and nothing else: a member §11.1 does not name would be a
        // fact about a header that no document states.
        typeof(HeaderFooterSpec).GetConstructors().ShouldHaveSingleItem()
            .GetParameters()
            .Select(static parameter => CSharpName(parameter.ParameterType))
            .ShouldBe(
                ["string", "string", "string", "string", "string", "string", "bool", "bool", "bool", "bool"]);
    }

    [Fact]
    public void The_module_references_the_four_projects_its_seam_names_and_nothing_downstream()
    {
        // FS-00 §4: "Dependency direction is strictly downward in the pipeline order". LAYOUT is
        // stage 5, so the four upstream projects are the ones §13's own signatures reach — declared
        // in this project file rather than inherited, because each is in a PUBLIC signature here.
        // The forbidden four are stage 7 or later, and FS-00 §3 R1 is the sharp end of it: "layout
        // knows nothing about PDF", which is a claim about this file before it is one about any code.
        string project = RepoPaths.Text(LayoutProject);

        foreach (string upstream in Upstream)
        {
            project.ShouldContain(
                $@"Include=""..\{upstream}\{upstream}.csproj""",
                customMessage: $"FS-03 §13 names a type from {upstream} in this module's own "
                    + "signatures; the reference has to be declared here rather than inherited.");
        }

        foreach (string downstream in Downstream)
        {
            project.ShouldNotContain(
                $@"Include=""..\{downstream}\{downstream}.csproj""",
                customMessage: $"'{LayoutProject}' references {downstream}, which is downstream of "
                    + "LAYOUT in FS-00 §4's pipeline order.");
        }

        foreach (string source in RepoPaths.Sources(LayoutSources))
        {
            string text = File.ReadAllText(source);
            foreach (string downstream in Downstream)
            {
                text.ShouldNotContain(
                    $"using {downstream}",
                    customMessage: $"'{RepoPaths.Relative(source)}' reaches into {downstream}. "
                        + "FS-00 §3 R1: the IR is the only interface the emitters see, and layout "
                        + "knows nothing about PDF.");
            }
        }

        // And the claim the forbidden list rests on, so it cannot be read off a solution layout
        // FS-00 no longer prints.
        RepoPaths.Text(Fs00).ShouldContain("Dependency direction is strictly downward in the pipeline order");
    }

    [Fact]
    public void The_seam_takes_the_library_target_frameworks_FS00_pins_rather_than_opting_out()
    {
        // FS-00 §5: "The engine targets `net8.0;net10.0` (library)". src/Directory.Build.props applies
        // that to every project under src/ unless the project sets $(RendlioSingleTargetProject) —
        // two do, and both are documented exceptions (the CLI executable and the Roslyn analyzer).
        //
        // This is a seam six children compile against, and every one of them is a library that will
        // multi-target. `dotnet new classlib` writes <TargetFramework>net10.0</TargetFramework>, which
        // is why the props file clears it explicitly; a project file that reinstated it would keep
        // building and keep passing its own tests, and would break at the moment the first net8.0
        // consumer referenced it — in that consumer's build, not here. So the opt-out is pinned where
        // the seam is, while the seam is still the only thing in the assembly.
        var project = System.Xml.Linq.XDocument.Load(RepoPaths.File(LayoutProject));

        foreach (string element in (string[])
            ["TargetFramework", "TargetFrameworks", "RendlioSingleTargetProject"])
        {
            project.Descendants(element).ShouldBeEmpty(
                $"'{LayoutProject}' sets <{element}>, which detaches it from FS-00 §5's "
                + "net8.0;net10.0 library pin in src/Directory.Build.props.");
        }

        RepoPaths.Text(Fs00).ShouldContain("targets `net8.0;net10.0` (library)");
    }

    [Fact]
    public void The_seam_holds_no_clock_no_randomness_and_no_environment_read()
    {
        // FS-03 §1 and FS-00 §3 R4: layout is a pure function of (model, options). RENDLIO001/002
        // are the build-time half and name three APIs exhaustively; this is the half that covers an
        // ambient read arriving by a route that is not one of the three — which is the whole reason
        // RenderOptions carries an injected date instead of the module sampling a clock.
        List<string> sources = [.. RepoPaths.Sources(LayoutSources)];

        sources.ShouldNotBeEmpty();
        foreach (string source in sources)
        {
            string text = File.ReadAllText(source);
            foreach (string ambient in AmbientReads)
            {
                text.ShouldNotContain(
                    ambient,
                    customMessage: $"'{RepoPaths.Relative(source)}' reads '{ambient}'. FS-03 §1 "
                        + "makes layout a pure function of (model, options): the date reaches it as "
                        + $"{nameof(RenderOptions)}.{nameof(RenderOptions.ReferenceDateTime)} and "
                        + $"the culture as {nameof(RenderOptions)}.{nameof(RenderOptions.Culture)}.");
            }
        }
    }

    /// <summary>§13's fenced sketch, bounded by the next heading.</summary>
    private static string Sketch() => Section(RepoPaths.Text(Fs03), SketchHeading, AfterSketch);

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>
    /// A sketched parameter list as <c>type name</c> pairs. Split on the comma because no type in
    /// §13 is a multi-argument generic; the whitespace fold is what lets the wrapped declarations
    /// read the same as the one-line ones.
    /// </summary>
    private static IEnumerable<string> Parameters(string declaration) =>
        declaration
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(static parameter => Regex.Replace(parameter, @"\s+", " ", RegexOptions.None));

    /// <summary>A type as C# spells it, which is how §13 spells it.</summary>
    private static string CSharpName(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return CSharpName(underlying) + "?";
        }

        if (type.IsGenericType)
        {
            string bare = type.Name.Split('`')[0];
            return bare + "<" + string.Join(", ", type.GetGenericArguments().Select(CSharpName)) + ">";
        }

        return type.FullName switch
        {
            "System.Int32" => "int",
            "System.Double" => "double",
            "System.Boolean" => "bool",
            "System.String" => "string",
            _ => type.Name,
        };
    }
}
