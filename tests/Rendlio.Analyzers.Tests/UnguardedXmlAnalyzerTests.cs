using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// RENDLIO005 against FS-12 §4: every XML part is read through
/// <c>Rendlio.Ooxml.GuardedXml.CreateReader</c>, so every other creation site is a build error. The
/// exemption is the point of the rule and gets as much coverage as the ban: it has to hold for the
/// real factory and fail for a namesake anywhere else.
/// </summary>
public sealed class UnguardedXmlAnalyzerTests
{
    private const string Rule = "RENDLIO005";

    /// <summary>An in-scope engine assembly (FS-12 §13): not a test project, not the harness.</summary>
    private const string Engine = "Rendlio.Ooxml";

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source, string assemblyName = Engine) =>
        AnalyzerHarness.RunAsync(new UnguardedXmlAnalyzer(), assemblyName, source);

    [Fact]
    public async Task XmlReader_Create_outside_GuardedXml_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static XmlReader Open(Stream part) => XmlReader.Create(part);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Xml.XmlReader.Create'");
    }

    [Fact]
    public async Task XmlReader_Create_inside_GuardedXml_is_the_exemption()
    {
        // This is src/Rendlio.Ooxml/GuardedXml.cs in miniature — the one legal creation site.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Rendlio.Ooxml;

            public static class GuardedXml
            {
                public static XmlReaderSettings CreateSettings() => new()
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                };

                public static XmlReader CreateReader(Stream stream) =>
                    XmlReader.Create(stream, CreateSettings());
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_GuardedXml_in_another_namespace_is_not_the_exemption()
    {
        // The exemption is one fully-qualified type, not a class name anyone can reuse.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Rendlio.Layout;

            internal static class GuardedXml
            {
                internal static XmlReader Open(Stream part) => XmlReader.Create(part);
            }
            """, "Rendlio.Layout");

        diagnostics.ShouldBeSingleError(Rule, "'System.Xml.XmlReader.Create'");
    }

    [Fact]
    public async Task A_nested_helper_inside_GuardedXml_is_covered_by_the_exemption()
    {
        // GuardedXml is the trust boundary, so anything declared inside it is inside the factory.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Rendlio.Ooxml;

            public static class GuardedXml
            {
                private static class Inner
                {
                    internal static XmlReader Open(Stream part) => XmlReader.Create(part);
                }

                public static XmlReader CreateReader(Stream stream) => Inner.Open(stream);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_exemption_survives_a_lambda_and_a_local_function_inside_the_factory()
    {
        // IsInsideGuardedXml walks up from SyntaxNodeAnalysisContext.ContainingSymbol, and a lambda
        // or a local function is where that symbol stops being the enclosing method. A false
        // positive here would fire inside the one type FS-12 §4 blesses — and the tempting fix
        // would be a suppression in the factory, which is exactly what this rule exists to prevent.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System;
            using System.IO;
            using System.Xml;

            namespace Rendlio.Ooxml;

            public static class GuardedXml
            {
                public static Func<Stream, XmlReader> Factory() => part => XmlReader.Create(part);

                public static XmlReader CreateReader(Stream stream)
                {
                    return Local(stream);

                    static XmlReader Local(Stream part) => XmlReader.Create(part);
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_GuardedXml_nested_in_another_type_is_not_the_exemption()
    {
        // The namespace axis is pinned above; this is the nesting axis. The exemption is the
        // fully-qualified name Rendlio.Ooxml.GuardedXml, so declaring a GuardedXml *inside* another
        // engine type is not a way out either — its full name is Rendlio.Ooxml.Outer.GuardedXml.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Rendlio.Ooxml;

            internal static class Outer
            {
                internal static class GuardedXml
                {
                    internal static XmlReader Open(Stream part) => XmlReader.Create(part);
                }
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Xml.XmlReader.Create'");
    }

    [Theory]
    [InlineData("System.Xml.Linq.XDocument", "Load", "System.IO.Stream part", "part")]
    [InlineData("System.Xml.Linq.XDocument", "Parse", "string text", "text")]
    [InlineData("System.Xml.Linq.XElement", "Load", "System.IO.Stream part", "part")]
    [InlineData("System.Xml.Linq.XElement", "Parse", "string text", "text")]
    public async Task Every_linq_to_xml_load_and_parse_entry_point_is_an_error(
        string type,
        string member,
        string parameter,
        string argument)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static object Open({{parameter}}) => {{type}}.{{member}}({{argument}});
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, $"'{type}.{member}'");
    }

    [Theory]
    [InlineData("Load", "System.IO.Stream part", "part")]
    [InlineData("LoadXml", "string text", "text")]
    public async Task The_dom_route_to_the_same_parser_is_an_error(string member, string parameter, string argument)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static object Open({{parameter}})
                {
                    var document = new System.Xml.XmlDocument();
                    document.{{member}}({{argument}});
                    return document;
                }
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, $"'System.Xml.XmlDocument.{member}'");
    }

    [Fact]
    public async Task Reading_through_a_reader_the_factory_handed_over_is_legal()
    {
        // RENDLIO005 guards creation. Consuming a guarded reader is what every parser does.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.Xml;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static int Count(XmlReader reader)
                {
                    int nodes = 0;
                    while (reader.Read())
                    {
                        nodes++;
                    }

                    return nodes;
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Building_an_XDocument_in_memory_is_legal()
    {
        // Only the loading and parsing entry points reach the unhardened parser; constructing a
        // tree from values the engine already holds does not.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.Xml.Linq;

            namespace Rendlio.Ooxml;

            internal static class Sheet
            {
                internal static XDocument Build() => new(new XElement("root"));
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cref_to_the_factory_is_not_a_creation()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            /// <summary>
            /// Never calls <see cref="System.Xml.XmlReader.Create(System.IO.Stream)"/> directly.
            /// </summary>
            internal static class Sheet
            {
                internal static int Run() => 1;
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Rendlio.Ooxml.Tests")]
    [InlineData("Rendlio.Harness")]
    [InlineData("gen-features")]
    public async Task Out_of_scope_assemblies_are_exempt(string assemblyName)
    {
        // FS-12 §13's scope rule. Test suites read XML directly all the time — ZipBuilder and the
        // hostile-fixture generators in tests/Rendlio.Ooxml.Tests among them.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.IO;
            using System.Xml;

            namespace Whatever;

            internal static class Sut
            {
                internal static XmlReader Open(Stream part) => XmlReader.Create(part);
            }
            """, assemblyName);

        diagnostics.ShouldBeEmpty();
    }
}
