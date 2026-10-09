using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

// The other half of FS-01 §4.10's contract: the document the carrier transcribes.
//
// PrintSettingsFixtureTests asserts the carrier against a committed workbook, and every expectation
// in it is a hand copy of the FS — which is exactly as trustworthy as the last time somebody
// re-read the FS. The risk is the one this work item was opened with, in its own words: "dropping
// one attribute costs a re-plumb in another front". A dropped attribute is invisible to every
// assertion written against the attributes somebody remembered, and so is its mirror image — a
// member FS-03 never asked for.
//
// These tests therefore read docs/FS/FS-01-parsing-model-styles.md, the only copy that is
// normative, and close both directions:
//
//   * §4.10's code block against the records Rendlio.Model ships — a member dropped, renamed,
//     re-typed or invented shows up here, and so does §4.1's `PrintSettings? Print` position,
//     which is public API;
//   * §4.10's mapping table against the reader — every attribute the FS says FS-03 consumes is
//     stated in a worksheet, and the member it lands on has to come back non-null.
//
// Same shape as ParseWarningsTests.FsTable pinning the registered warning wording to FS-01's own
// table, and SandboxPolicyContractTests pinning the FS-12 §16 deny-list to the FS modules that own
// the options rather than to a table of its own.
public sealed partial class PrintSettingsFsTableTests
{
    private const string Fs01 = "docs/FS/FS-01-parsing-model-styles.md";
    private const string CarrierHeading = "### 4.10 Print settings (raw carrier)";
    private const string MappingHeader = "| markup | member | consumed by |";
    private const string Fence = "```csharp";

    /// <summary>
    /// The element the mapping table's one element-only row hangs its six children on. That row
    /// names <c>oddHeader</c>…<c>firstFooter</c> with no parent, because §4.10's prose and its code
    /// block both put them on <see cref="Rendlio.Model.HeaderFooter"/>; the parse below asserts
    /// that exactly one row is shaped that way, so a second element-only row fails rather than
    /// being silently mis-parented.
    /// </summary>
    private const string HeaderFooterElement = "headerFooter";

    /// <summary>
    /// The value every attribute of the drive is stated with. <c>1</c> is in the lexical space of
    /// <c>xsd:boolean</c>, of an unsigned index and of <c>xsd:double</c> at once, and a raw string
    /// member carries it verbatim — so one value exercises every reader
    /// <see cref="PrintSettingsReader"/> uses, and the run's <em>silence</em> (no W2010) is itself
    /// the assertion that each of them accepted it.
    /// </summary>
    private const string Stated = "1";

    /// <summary>
    /// Every record §4.10 declares, plus §4.1's <see cref="Sheet"/> — the one member of it this
    /// section fills in, and the reason a hand-named row belongs in a list otherwise read off the
    /// document: the position of a positional record's parameter is public API, and <c>Print</c>
    /// was inserted before <c>Detections</c> rather than appended.
    /// </summary>
    public static TheoryData<string> DeclaredRecords
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string record in CarrierRecords())
            {
                data.Add(record);
            }

            data.Add(nameof(Sheet));

            return data;
        }
    }

    [Fact]
    public void The_FS_document_still_holds_the_section_the_carrier_transcribes()
    {
        // Read before anything is compared to it: a fence parser that matched no record, or a table
        // parser that matched no row, would make every assertion below vacuous and all of them
        // would pass green.
        IReadOnlyList<string> records = CarrierRecords();
        SortedDictionary<string, SortedSet<string>> markup = MappedAttributes();

        // Six records, each of which has to be a type Rendlio.Model publishes. A seventh is a shape
        // change and should arrive as a diff on this line.
        records.Count.ShouldBe(6);
        foreach (string record in records)
        {
            Model(record).IsPublic.ShouldBeTrue(record);
        }

        // The table's own claim is "one row per thing FS-03 consumes", and what FS-03 §5, §6.2 and
        // §11.1 consume between them hangs off seven elements. The loose attribute bound is what
        // keeps a reformatted table from silently shrinking the set under test.
        markup.Count.ShouldBe(7);
        markup.Values.Sum(static attributes => attributes.Count).ShouldBeGreaterThanOrEqualTo(35);
        HeaderFooterStrings().Count.ShouldBe(6);
    }

    [Theory]
    [MemberData(nameof(DeclaredRecords))]
    public void Every_record_the_FS_declares_has_the_shape_the_model_ships(string record)
    {
        // Names, types, nullability and order, against the FS's own C# sketch. Nullability is half
        // the point: §4.10 rule 2 turns on it — @scaleWithDoc and @alignWithMargins default to
        // *true* in FS-03 §11.4, so a member that lost its `?` would hand FS-03 a fabricated
        // `false` it could not tell from a stated one — and order is the other half, because these
        // are positional records and a consumer compiles against the position.
        IReadOnlyList<string> declared = Declaration(record);
        ConstructorInfo constructor = Model(record).GetConstructors()
            .MaxBy(static candidate => candidate.GetParameters().Length)
            .ShouldNotBeNull(record);
        var nullability = new NullabilityInfoContext();

        constructor.GetParameters()
            .Select(parameter => Spell(nullability, parameter))
            .ShouldBe(declared, record);
    }

    [Fact]
    public void Every_attribute_the_FS_mapping_table_names_reaches_the_carrier()
    {
        // The drive: a worksheet stating every attribute the table names — read off the table, not
        // remembered — and then the assertion that no member of the carrier came back null. A row
        // the reader does not wire fails on the member it names; a member the reader fills from
        // nothing fails the theory above. Between them, an attribute cannot be dropped silently.
        string markup = Markup();
        WorksheetRunResult run = WorksheetRun.Build(TestPackage.WithWorksheetBody("<sheetData/>" + markup));

        // Every value is `1`, which is in each of the lexical spaces the carrier reads, so a W2010
        // here would mean a reader refused a value the schema admits.
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);

        Reached(run.Only.Sheet.Print.ShouldNotBeNull(), nameof(PrintSettings), markup);
    }

    /// <summary>
    /// Asserts that every member of a carrier record — and of every record and list member it
    /// holds — came back with something the file stated.
    /// </summary>
    /// <param name="carrier">The record to walk.</param>
    /// <param name="path">Where it sits, for the failure message.</param>
    /// <param name="markup">The input, so a failure names the markup that should have filled it.</param>
    /// <remarks>
    /// Walked by reflection rather than member by member, so a member added to a record with no
    /// reader behind it fails here without anybody remembering to extend a list.
    /// </remarks>
    private static void Reached(object carrier, string path, string markup)
    {
        foreach (PropertyInfo property in carrier.GetType().GetProperties())
        {
            string name = path + "." + property.Name;
            object member = property.GetValue(carrier).ShouldNotBeNull(
                $"{name} is null although FS-01 §4.10's mapping table names markup for it, and the "
                    + $"input states it:\n{markup}");

            if (member is System.Collections.IEnumerable items and not string)
            {
                List<object?> list = [.. items.Cast<object?>()];
                list.ShouldNotBeEmpty(name);
                foreach (object? item in list)
                {
                    Reached(item.ShouldNotBeNull(name), name + "[]", markup);
                }
            }
            else if (string.Equals(
                member.GetType().Namespace,
                typeof(PrintSettings).Namespace,
                StringComparison.Ordinal))
            {
                Reached(member, name, markup);
            }
        }
    }

    /// <summary>
    /// The worksheet children that state every attribute the mapping table names, each with
    /// <see cref="Stated"/>.
    /// </summary>
    /// <returns>The markup, as the children of a <c>worksheet</c> element.</returns>
    /// <remarks>
    /// Emitted in the parse's own (alphabetical) order rather than the schema's, because the pass
    /// reads these elements wherever they sit relative to each other — which is
    /// <c>PrintSettingsReaderTests</c>'s subject and not this one's.
    /// </remarks>
    private static string Markup()
    {
        var xml = new StringBuilder();
        IReadOnlyList<string> strings = HeaderFooterStrings();

        foreach ((string path, SortedSet<string> attributes) in MappedAttributes())
        {
            string[] segments = path.Split('/');
            for (int depth = 0; depth < segments.Length - 1; depth++)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<{segments[depth]}>");
            }

            xml.Append(CultureInfo.InvariantCulture, $"<{segments[^1]}");
            foreach (string attribute in attributes)
            {
                xml.Append(CultureInfo.InvariantCulture, $" {attribute}=\"{Stated}\"");
            }

            if (string.Equals(segments[^1], HeaderFooterElement, StringComparison.Ordinal))
            {
                xml.Append('>');
                foreach (string element in strings)
                {
                    xml.Append(CultureInfo.InvariantCulture, $"<{element}>{Stated}</{element}>");
                }

                xml.Append(CultureInfo.InvariantCulture, $"</{segments[^1]}>");
            }
            else
            {
                xml.Append("/>");
            }

            for (int depth = segments.Length - 2; depth >= 0; depth--)
            {
                xml.Append(CultureInfo.InvariantCulture, $"</{segments[depth]}>");
            }
        }

        return xml.ToString();
    }

    /// <summary>The mapping table's markup column, as the element path each attribute hangs on.</summary>
    /// <returns>Element path to attribute names, both in a deterministic order.</returns>
    /// <remarks>
    /// A row states its attributes as <c>element/@name</c> once and then as bare <c>@name</c>
    /// tokens, and one row (the breaks) states two element paths and four bare attributes meant for
    /// both — so a row's attributes are taken to belong to every element path the same row names,
    /// which is the cross product below.
    /// </remarks>
    private static SortedDictionary<string, SortedSet<string>> MappedAttributes()
    {
        SortedDictionary<string, SortedSet<string>> mapped = [];
        foreach (string cell in MarkupCells())
        {
            (List<string> paths, List<string> attributes, _) = Tokens(cell);
            foreach (string path in paths)
            {
                if (!mapped.TryGetValue(path, out SortedSet<string>? names))
                {
                    names = [];
                    mapped[path] = names;
                }

                names.UnionWith(attributes);
            }
        }

        return mapped;
    }

    /// <summary>The six <c>headerFooter</c> children of the table's one element-only row.</summary>
    /// <returns>The child element names, in the order the FS lists them.</returns>
    private static List<string> HeaderFooterStrings()
    {
        List<string> found = [];
        int rows = 0;
        foreach (string cell in MarkupCells())
        {
            (_, _, List<string> children) = Tokens(cell);
            if (children.Count == 0)
            {
                continue;
            }

            rows++;
            found = children;
        }

        // One such row, or the parent named above is an assumption rather than a reading.
        rows.ShouldBe(1);

        return found;
    }

    /// <summary>Splits one markup cell into the three token shapes the table uses.</summary>
    /// <param name="cell">The cell's text.</param>
    /// <returns>Element paths, attribute names, and element names stated with no parent.</returns>
    private static (List<string> Paths, List<string> Attributes, List<string> Children) Tokens(string cell)
    {
        List<string> paths = [];
        List<string> attributes = [];
        List<string> children = [];

        foreach (Match match in Backticked().Matches(cell))
        {
            string token = match.Groups["token"].Value;
            int attribute = token.IndexOf("/@", StringComparison.Ordinal);
            if (attribute >= 0)
            {
                paths.Add(token[..attribute]);
                attributes.Add(token[(attribute + 2)..]);
            }
            else if (token.StartsWith('@'))
            {
                attributes.Add(token[1..]);
            }
            else if (token.Contains('/', StringComparison.Ordinal))
            {
                paths.Add(token);
            }
            else
            {
                children.Add(token);
            }
        }

        return (paths, attributes, children);
    }

    /// <summary>The mapping table's first column, one entry per row.</summary>
    /// <returns>The cells, in document order.</returns>
    private static List<string> MarkupCells()
    {
        string section = CarrierSection();
        int start = section.IndexOf(MappingHeader, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"§4.10's mapping table is gone from {Fs01}");

        List<string> cells = [];

        // Past the header row and the |---| separator, and stopping at the first line that is not a
        // row — §4.10 carries a second table ("Deliberately not carried") whose rows must not
        // arrive here as attributes to state.
        foreach (string line in section[start..].Split('\n').Skip(2))
        {
            string row = line.Trim();
            if (!row.StartsWith('|'))
            {
                break;
            }

            cells.Add(row.Split('|')[1]);
        }

        return cells;
    }

    /// <summary>The records §4.10's own code block declares.</summary>
    /// <returns>Their names, in declaration order.</returns>
    private static IReadOnlyList<string> CarrierRecords() =>
    [
        .. RecordDeclarations().Matches(CodeBlock(CarrierSection()))
            .Select(static match => match.Groups["name"].Value),
    ];

    /// <summary>One record's parameter list as the FS writes it, comments stripped.</summary>
    /// <param name="record">The record's name.</param>
    /// <returns>One <c>type name</c> entry per parameter, in declaration order.</returns>
    /// <remarks>
    /// Matched against the whole document rather than one section: <see cref="Sheet"/> is declared
    /// in §4.1 and the six carriers in §4.10, and a name the document declares twice fails here
    /// rather than picking a copy.
    /// </remarks>
    private static IReadOnlyList<string> Declaration(string record) =>
    [
        .. Parameters(RecordDeclarations().Matches(Document())
            .Single(match => string.Equals(match.Groups["name"].Value, record, StringComparison.Ordinal))
            .Groups["parameters"].Value),
    ];

    /// <summary>Splits a declared parameter list on the commas that separate parameters.</summary>
    /// <param name="declared">The text between the record's parentheses.</param>
    /// <returns>Each parameter, whitespace collapsed to one space.</returns>
    private static IEnumerable<string> Parameters(string declared)
    {
        string text = Comment().Replace(declared, string.Empty);
        var parameter = new StringBuilder();
        int generic = 0;

        foreach (char character in text)
        {
            switch (character)
            {
                // A comma inside angle brackets belongs to a type-argument list and not to the
                // parameter list. No record here has one today, and one that gains it must not
                // split into halves that spell nothing.
                case '<':
                    generic++;
                    parameter.Append(character);
                    break;
                case '>':
                    generic--;
                    parameter.Append(character);
                    break;
                case ',' when generic == 0:
                    yield return Collapse(parameter);
                    parameter.Clear();
                    break;
                default:
                    parameter.Append(character);
                    break;
            }
        }

        string last = Collapse(parameter);
        if (last.Length > 0)
        {
            yield return last;
        }
    }

    private static string Collapse(StringBuilder parameter) =>
        Whitespace().Replace(parameter.ToString(), " ").Trim();

    /// <summary>One constructor parameter, spelled the way the FS's C# sketch spells it.</summary>
    /// <param name="nullability">The context that reads the parameter's nullable annotation.</param>
    /// <param name="parameter">The parameter.</param>
    /// <returns>Its <c>type name</c> text.</returns>
    private static string Spell(NullabilityInfoContext nullability, ParameterInfo parameter)
    {
        Type type = parameter.ParameterType;
        Type? underlying = Nullable.GetUnderlyingType(type);
        string spelled = underlying is not null
            ? Name(underlying) + "?"
            : Name(type)
                + (nullability.Create(parameter).WriteState == NullabilityState.Nullable ? "?" : string.Empty);

        return spelled + " " + parameter.Name;
    }

    private static string Name(Type type) => type switch
    {
        _ when type == typeof(bool) => "bool",
        _ when type == typeof(int) => "int",
        _ when type == typeof(double) => "double",
        _ when type == typeof(string) => "string",
        _ when type.IsGenericType => string.Create(
            CultureInfo.InvariantCulture,
            $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}"
                + $"<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"),
        _ => type.Name,
    };

    private static Type Model(string record) =>
        typeof(PrintSettings).Assembly.GetType($"{typeof(PrintSettings).Namespace}.{record}")
            .ShouldNotBeNull($"Rendlio.Model publishes no record '{record}', which {Fs01} declares.");

    /// <summary>The §4.10 section, sliced out by heading so no other section contributes.</summary>
    private static string CarrierSection()
    {
        string document = Document();
        int start = document.IndexOf(CarrierHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"'{CarrierHeading}' is gone from {Fs01}");

        // §4.10 is the last subsection of §4, so the slice ends at the next heading of either
        // level — a `### ` never arrives and `## 5.` does.
        int from = start + CarrierHeading.Length;
        int sibling = document.IndexOf("\n### ", from, StringComparison.Ordinal);
        int parent = document.IndexOf("\n## ", from, StringComparison.Ordinal);
        int end = sibling < 0 || (parent >= 0 && parent < sibling) ? parent : sibling;

        return end < 0 ? document[start..] : document[start..end];
    }

    /// <summary>The first fenced C# block of a section.</summary>
    private static string CodeBlock(string section)
    {
        int open = section.IndexOf(Fence, StringComparison.Ordinal);
        open.ShouldBeGreaterThanOrEqualTo(0, $"§4.10's C# sketch is gone from {Fs01}");

        int start = open + Fence.Length;
        int close = section.IndexOf("```", start, StringComparison.Ordinal);
        close.ShouldBeGreaterThanOrEqualTo(0, $"§4.10's C# sketch is unterminated in {Fs01}");

        return section[start..close];
    }

    private static string Document() =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, Fs01.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>A record declaration in an FS code sketch, up to the <c>);</c> that ends it.</summary>
    [GeneratedRegex(
        @"public sealed record (?<name>\w+)\((?<parameters>.*?)\);",
        RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex RecordDeclarations();

    /// <summary>One backticked token of a table cell.</summary>
    [GeneratedRegex("`(?<token>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex Backticked();

    /// <summary>A trailing line comment in an FS code sketch.</summary>
    [GeneratedRegex(@"//[^\n]*", RegexOptions.CultureInvariant)]
    private static partial Regex Comment();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
