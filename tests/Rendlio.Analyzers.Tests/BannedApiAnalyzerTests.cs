using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// RENDLIO001 against FS-12 §13's banned-API table, row by row. Every positive case is paired with
/// the nearest legal call it must not swallow, because a ban that also fires on
/// <c>Activator.CreateInstance(typeof(T))</c>, on <c>object.GetType()</c>, or on a method the engine
/// itself calls <c>Process</c> would get suppressed rather than obeyed.
/// </summary>
public sealed class BannedApiAnalyzerTests
{
    private const string Rule = "RENDLIO001";

    /// <summary>An in-scope engine assembly (FS-12 §13): not a test project, not the harness.</summary>
    private const string Engine = "Rendlio.Ooxml";

    private const string NativeInterop = """
        using System.Runtime.InteropServices;

        namespace Rendlio.Interop;

        internal static class Sut
        {
            [DllImport("native")]
            internal static extern int Version();
        }
        """;

    /// <summary>
    /// A <c>LibraryImport</c> declaration with its implementing part written out by hand. In a real
    /// build the interop source generator supplies that part; these compilations run no generators,
    /// and the analyzer reads the attribute either way.
    /// </summary>
    private const string SourceGeneratedNativeInterop = """
        using System.Runtime.InteropServices;

        namespace Rendlio.Interop;

        internal static partial class Sut
        {
            [LibraryImport("native")]
            internal static partial int Version();

            internal static partial int Version() => 0;
        }
        """;

    /// <summary>
    /// The same P/Invoke as <see cref="NativeInterop"/>, spelled as a local <c>static extern</c>
    /// function. Legal C# since 9.0, and a real P/Invoke — the compiler emits the interop stub.
    /// <c>LibraryImport</c> has no local-function spelling: it requires a partial method.
    /// </summary>
    private const string LocalFunctionNativeInterop = """
        using System.Runtime.InteropServices;

        namespace Rendlio.Interop;

        internal static class Sut
        {
            internal static int Version()
            {
                [DllImport("native")]
                static extern int Inner();

                return Inner();
            }
        }
        """;

    /// <summary>Two local-function P/Invokes: one inside another local function, one inside a lambda.</summary>
    private const string NestedLocalFunctionNativeInterop = """
        using System;
        using System.Runtime.InteropServices;

        namespace Rendlio.Interop;

        internal static class Sut
        {
            internal static int Nested()
            {
                return Outer();

                static int Outer()
                {
                    [DllImport("native")]
                    static extern int Deep();

                    return Deep();
                }
            }

            internal static Func<int> InsideALambda() => () =>
            {
                [DllImport("native")]
                static extern int FromLambda();

                return FromLambda();
            };
        }
        """;

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source, string assemblyName = Engine) =>
        AnalyzerHarness.RunAsync(new BannedApiAnalyzer(), assemblyName, source);

    [Fact]
    public async Task Clean_engine_code_reports_nothing()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.Text;

            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static string Join(string left, string right) =>
                    new StringBuilder(left).Append(right).ToString();
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- §13 row 1 — System.Diagnostics.Process, all members ----

    [Fact]
    public async Task Process_start_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static void Run() => System.Diagnostics.Process.Start("cmd");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Diagnostics.Process'");
    }

    [Fact]
    public async Task A_field_typed_as_Process_is_an_error_without_being_called()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal sealed class Sut
            {
                private System.Diagnostics.Process? _held;

                internal bool Idle => _held is null;
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Diagnostics.Process'");
    }

    [Fact]
    public async Task An_engine_method_of_its_own_called_Process_is_legal()
    {
        // The ban is on a symbol, never on the word. "Process" is ordinary vocabulary in a
        // rendering pipeline, and a textual rule would make it unusable.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static int Process(int value) => value + 1;

                internal static int Run() => Process(1);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- §13 row 2 — no dynamic code ----

    [Theory]
    [InlineData("Load")]
    [InlineData("LoadFrom")]
    [InlineData("LoadFile")]
    public async Task Assembly_loading_is_an_error(string member)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => System.Reflection.Assembly.{{member}}("Foo");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, $"'System.Reflection.Assembly.{member}'");
    }

    [Fact]
    public async Task AssemblyLoadContext_LoadFromStream_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run(System.IO.Stream part) =>
                    System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(part);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Runtime.Loader.AssemblyLoadContext.LoadFromStream'");
    }

    [Fact]
    public async Task The_rest_of_AssemblyLoadContext_is_legal()
    {
        // Only LoadFromStream is a §13 row — the type itself is not banned.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static string? Run() => System.Runtime.Loader.AssemblyLoadContext.Default.Name;
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reflection_Emit_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => typeof(System.Reflection.Emit.DynamicMethod);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Reflection.Emit.DynamicMethod'");
    }

    [Fact]
    public async Task Reflection_outside_Emit_is_legal()
    {
        // §13 bans System.Reflection.Emit.*, not System.Reflection.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => typeof(System.Reflection.MethodInfo);
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- §13 row 3 — no reflection over type names ----

    [Fact]
    public async Task Activator_CreateInstance_from_a_name_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object? Run() => System.Activator.CreateInstance("Asm", "Type");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Activator.CreateInstance'");
    }

    [Fact]
    public async Task Activator_CreateInstance_from_a_resolved_Type_is_legal()
    {
        // §13's row is CreateInstance(string, ...): the hazard is the type *name*, not the API.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object? Run() => System.Activator.CreateInstance(typeof(Sut));
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Type_GetType_from_a_name_is_an_error()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static System.Type? Run(string name) => System.Type.GetType(name);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Type.GetType'");
    }

    [Fact]
    public async Task Object_GetType_is_legal()
    {
        // object.GetType() is a different symbol from Type.GetType(string), and the engine uses it.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static string Run(object value) => value.GetType().Name;
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- §13 row 4 — System.Net.* ----

    [Theory]
    [InlineData("System.Net.Http.HttpClient")]
    [InlineData("System.Net.Sockets.Socket")]
    [InlineData("System.Net.WebRequest")]
    [InlineData("System.Net.Dns")]
    public async Task Every_System_Net_api_the_row_names_is_an_error(string type)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($$"""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => typeof({{type}});
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, $"'{type}'");
    }

    [Fact]
    public async Task An_unused_System_Net_import_is_not_a_use()
    {
        // Nothing is reached, so nothing is used — and IDE0005 already fails the build on a
        // redundant using, so this is not a hole the rule has to cover.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.Net.Http;

            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static int Run() => 1;
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_alias_does_not_hide_a_banned_type()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using Client = System.Net.Http.HttpClient;

            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => typeof(Client);
            }
            """);

        // Two references to one banned type: the alias declaration, and the use that resolves
        // through it. Both name the type the alias was meant to hide.
        diagnostics.Length.ShouldBe(2);
        foreach (Diagnostic diagnostic in diagnostics)
        {
            diagnostic.Id.ShouldBe(Rule);
            diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("'System.Net.Http.HttpClient'");
        }
    }

    [Fact]
    public async Task A_cref_to_a_banned_api_is_not_a_use()
    {
        // Documentation explaining why an API is banned must not itself be the violation.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            /// <summary>
            /// Replaces <see cref="System.Diagnostics.Process"/>, which FS-12 §13 bans.
            /// </summary>
            internal static class Sut
            {
                internal static int Run() => 1;
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_using_static_does_not_hide_a_banned_member()
    {
        // The one bypass the type-anchored design has to answer for. BannedApiAnalyzer skips
        // members of a banned type on the grounds that "the type is named somewhere in engine code,
        // and that name is where the error belongs" — `using static` is the construct that moves
        // that name out of the call site, so the import had better still be the diagnostic.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using static System.Diagnostics.Process;

            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static void Run() => Start("cmd");
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Diagnostics.Process'");
    }

    [Fact]
    public async Task The_System_Net_row_is_the_whole_namespace_tree_not_only_the_four_names_it_lists()
    {
        // §13 row 4 reads "System.Net.* (Sockets, Http, WebRequest, Dns)": the parenthesical is a
        // gloss on the tree, not the extent of it. IPAddress is in neither of the four and is
        // banned — narrowing the table to the listed names would need FS-12 changed first, and
        // this is what would go red if someone did it in code instead.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static object Run() => typeof(System.Net.IPAddress);
            }
            """);

        diagnostics.ShouldBeSingleError(Rule, "'System.Net.IPAddress'");
    }

    [Fact]
    public async Task A_namespace_that_merely_starts_with_a_banned_one_is_legal()
    {
        // SymbolFacts.IsWithinNamespace requires a '.' after the banned root, so the ban on
        // System.Net does not reach a "System.Nettle". Nothing in the BCL is shaped like that, so
        // the snippet declares the namespace itself — the separator check has no other test.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace System.Nettle
            {
                internal static class Knitting
                {
                    internal static int Stitches => 1;
                }
            }

            namespace Rendlio.Ooxml
            {
                internal static class Sut
                {
                    internal static int Run() => System.Nettle.Knitting.Stitches;
                }
            }
            """);

        diagnostics.ShouldBeEmpty();
    }

    // ---- The DllImport / LibraryImport allowlist ----

    [Theory]
    [InlineData("Rendlio.Text")]
    [InlineData("Rendlio.Recalc")]
    public async Task DllImport_is_allowed_in_the_two_native_interop_assemblies(string assemblyName)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(NativeInterop, assemblyName);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Rendlio.Ooxml")]
    [InlineData("Rendlio.Layout")]
    [InlineData("Rendlio.Render.Pdf")]
    [InlineData("Rendlio.Engine")]
    [InlineData("Rendlio")]
    public async Task DllImport_anywhere_else_is_an_error(string assemblyName)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(NativeInterop, assemblyName);

        diagnostics.ShouldBeSingleError(Rule, "A [DllImport] declaration");
    }

    [Theory]
    [InlineData("Rendlio.Text.Rasterizer")]
    [InlineData("Rendlio.TextLayout")]
    [InlineData("Rendlio.Recalc.Shim")]
    public async Task The_allowlist_is_the_two_assembly_names_exactly_not_a_prefix(string assemblyName)
    {
        // The WI calls this allowlist load-bearing and says it may not be weakened. Matching
        // "Rendlio.Text" as a *prefix* rather than a name would silently admit every future
        // Rendlio.Text.* project to unrestricted P/Invoke — the cheapest possible weakening, and
        // one an ordinary refactor could introduce. RendlioScope.AllowsNativeInterop compares for
        // equality; this is what holds it there.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(NativeInterop, assemblyName);

        diagnostics.ShouldBeSingleError(Rule, "A [DllImport] declaration");
    }

    [Fact]
    public async Task LibraryImport_follows_the_same_allowlist()
    {
        ImmutableArray<Diagnostic> allowed = await RunAsync(SourceGeneratedNativeInterop, "Rendlio.Text");
        allowed.ShouldBeEmpty();

        ImmutableArray<Diagnostic> banned = await RunAsync(SourceGeneratedNativeInterop, Engine);
        banned.ShouldBeSingleError(Rule, "A [LibraryImport] declaration");
    }

    [Theory]
    [InlineData("Rendlio.Engine", "Rendlio.Engine", "NativeFile", true)]
    [InlineData("Rendlio.Engine", "Rendlio.Engine", "NativeFileOfAnotherKind", false)]
    [InlineData("Rendlio.Engine", "Rendlio.Engine", "PartialOutputScope", false)]
    [InlineData("Rendlio.Engine", "Rendlio.Engine.Inner", "NativeFile", false)]
    [InlineData("Rendlio.Ooxml", "Rendlio.Engine", "NativeFile", false)]
    [InlineData("Rendlio.Cli", "Rendlio.Engine", "NativeFile", false)]
    public async Task One_type_of_the_engine_may_ask_the_system_and_nothing_beside_it(
        string assemblyName, string @namespace, string type, bool allowed)
    {
        // §13 admits a type here and not an assembly: the engine reads hostile files, so a P/Invoke
        // anywhere else in it is as much an error as it was before.
        string member = NativeInterop
            .Replace("Rendlio.Interop", @namespace, StringComparison.Ordinal)
            .Replace("class Sut", "class " + type, StringComparison.Ordinal);
        string local = LocalFunctionNativeInterop
            .Replace("Rendlio.Interop", @namespace, StringComparison.Ordinal)
            .Replace("class Sut", "class " + type, StringComparison.Ordinal);

        foreach (string source in new[] { member, local })
        {
            source.ShouldContain(type);
            ImmutableArray<Diagnostic> diagnostics = await RunAsync(source, assemblyName);

            if (allowed)
            {
                diagnostics.ShouldBeEmpty();
            }
            else
            {
                diagnostics.ShouldBeSingleError(Rule, "A [DllImport] declaration");
            }
        }
    }

    [Theory]
    [InlineData("Rendlio.Ooxml")]
    [InlineData("Rendlio.Model")]
    public async Task DllImport_on_a_local_function_is_an_error(string assemblyName)
    {
        // Regression, review round 1: this spelling compiled clean in every engine project.
        // Roslyn drives symbol actions from a named type's declared members and never raises them
        // for a local function, so the allowlist saw only half the ways C# spells a P/Invoke — and
        // this half is a real one: drop the attribute and the compiler demands it back with CS0626.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(LocalFunctionNativeInterop, assemblyName);

        diagnostics.ShouldBeSingleError(Rule, "A [DllImport] declaration");
    }

    [Theory]
    [InlineData("Rendlio.Text")]
    [InlineData("Rendlio.Recalc")]
    public async Task DllImport_on_a_local_function_is_allowed_in_the_two_interop_assemblies(string assemblyName)
    {
        // The other half of the regression: closing the hole must not close it on the two
        // assemblies §13 allows, whichever way they spell their P/Invoke.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(LocalFunctionNativeInterop, assemblyName);

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_local_function_is_reached_however_deeply_it_is_nested()
    {
        // One diagnostic per declaration, and the syntax action sees a local function wherever it
        // sits — inside another local function, or inside a lambda body.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(NestedLocalFunctionNativeInterop);

        diagnostics.Length.ShouldBe(2);
        foreach (Diagnostic diagnostic in diagnostics)
        {
            diagnostic.Id.ShouldBe(Rule);
            diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("A [DllImport] declaration");
        }
    }

    [Fact]
    public async Task Both_spellings_of_the_same_P_Invoke_report_identically()
    {
        // The two dispatch paths share one diagnostic factory precisely so they cannot drift, and
        // this is what drift would look like: a different message, or a squiggle somewhere else.
        // The span is the attribute the developer wrote — NativeInteropLocation's fallback to the
        // method's own location is there for a P/Invoke inherited from a referenced assembly, which
        // has no syntax in engine code to point at, and must not be what a source declaration hits.
        Diagnostic onAMember = (await RunAsync(NativeInterop)).ShouldHaveSingleItem();
        Diagnostic onALocalFunction = (await RunAsync(LocalFunctionNativeInterop)).ShouldHaveSingleItem();

        Span(onAMember, NativeInterop).ShouldBe(Span(onALocalFunction, LocalFunctionNativeInterop));
        Span(onAMember, NativeInterop).ShouldBe("""DllImport("native")""");
        onALocalFunction.GetMessage(CultureInfo.InvariantCulture)
            .ShouldBe(onAMember.GetMessage(CultureInfo.InvariantCulture));

        static string Span(Diagnostic diagnostic, string source) =>
            source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length);
    }

    // ---- FS-12 §13's scope rule ----

    [Theory]
    [InlineData("Rendlio.Ooxml.Tests")]
    [InlineData("Rendlio.Harness")]
    [InlineData("gen-features")]
    public async Task Out_of_scope_assemblies_are_exempt(string assemblyName)
    {
        // §13: "all Rendlio.* projects except tests and Rendlio.Harness". Five bans at once —
        // both spellings of a P/Invoke among them, so the syntax action stays inside the scope
        // guard too — and still silent.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            using System.Runtime.InteropServices;

            namespace Whatever;

            internal static class Sut
            {
                internal static void Spawn() => System.Diagnostics.Process.Start("cmd");

                internal static object Net() => typeof(System.Net.Http.HttpClient);

                internal static object Load() => System.Reflection.Assembly.Load("Foo");

                [DllImport("native")]
                internal static extern int Version();

                internal static int Local()
                {
                    [DllImport("native")]
                    static extern int Inner();

                    return Inner();
                }
            }
            """, assemblyName);

        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Rendlio.OoxmlTests")]
    [InlineData("Rendlio.Harness.Extras")]
    public async Task Both_scope_exemptions_are_exact_and_do_not_leak_to_lookalike_names(string assemblyName)
    {
        // §13 exempts test projects and Rendlio.Harness. The exemption is the ".Tests" suffix and
        // the Harness name itself, so a project that merely resembles one of them is still engine
        // code. Without this, a scope rule loosened to "contains Tests" or "starts with
        // Rendlio.Harness" would exempt real engine assemblies and nothing would notice.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Rendlio.Ooxml;

            internal static class Sut
            {
                internal static void Spawn() => System.Diagnostics.Process.Start("cmd");
            }
            """, assemblyName);

        diagnostics.ShouldBeSingleError(Rule, "'System.Diagnostics.Process'");
    }

    [Fact]
    public async Task A_non_Rendlio_assembly_is_out_of_scope_even_without_a_dot()
    {
        // §13's scope is "all Rendlio.* projects": the prefix needs its separator, so "RendlioTool"
        // is a different product and not this rule's business. Pinned because it is the same
        // separator logic the namespace matching uses, and because widening it would put every
        // consumer's assembly in scope.
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace Whatever;

            internal static class Sut
            {
                internal static void Spawn() => System.Diagnostics.Process.Start("cmd");
            }
            """, "RendlioTool");

        diagnostics.ShouldBeEmpty();
    }
}
