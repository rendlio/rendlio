using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// The contracts every live rule shares: that the verdict and the message never move with the
/// culture, that repeating a run reproduces it exactly, and that the public
/// <see cref="DiagnosticAnalyzer.Initialize"/> override honours the argument check its documentation
/// promises.
/// </summary>
/// <remarks>
/// <para>The culture cases are not ceremony. Every string FS-12 §13's scope rule turns on —
/// <c>Rendlio.</c>, <c>Rendlio.Text</c>, <c>Rendlio.Recalc</c>, <c>.Tests</c> — contains the letter
/// <c>i</c>, and <c>tr-TR</c> maps <c>i</c> to <c>İ</c>. <see cref="RendlioScope"/> compares
/// ordinally today, so the rules hold; the moment one of those comparisons is "tidied" into a
/// case-insensitive or culture-aware form, RENDLIO001 stops enforcing on a Turkish developer's
/// machine and the DllImport allowlist stops admitting <c>Rendlio.Text</c> on it. That failure would
/// be invisible in CI, which runs neither culture. The same holds for every other ordinal match the
/// rules make — <c>System.Random</c>, <c>Rendlio.Report.Features</c>,
/// <c>Rendlio.Report.FeatureIdAttribute</c>, <c>Rendlio.Ooxml.GuardedXml</c> — which is why each
/// analyzer is driven through these cases rather than only the first two.</para>
/// <para>Each culture test opens with <see cref="ShouldBeARealCulture"/>. Asserting on
/// <c>CultureInfo.Name</c> would not do: under <c>InvariantGlobalization</c> a fabricated
/// <c>tr-TR</c> still reports the name <c>tr-TR</c> while carrying invariant data, so the name check
/// passes and every assertion after it becomes vacuous. Formatting a number is the cheapest probe
/// that reads the culture's actual data — the same guard
/// <c>Rendlio.Ir.Tests/IrCultureInvarianceTests</c> uses.</para>
/// </remarks>
public sealed class AnalyzerContractTests
{
    /// <summary>An in-scope engine assembly (FS-12 §13): not a test project, not the harness.</summary>
    private const string Engine = "Rendlio.Ooxml";

    /// <summary>
    /// One file that violates all four live rules, so every one of them reports something on the
    /// same run: three RENDLIO001 findings, two RENDLIO002, one RENDLIO003 and one RENDLIO005.
    /// The P/Invoke is a local function deliberately: RENDLIO001 reaches it through a second
    /// dispatch path (a syntax action, not the symbol action the other rows use), and without it
    /// here every assertion below would hold for only half that rule.
    /// </summary>
    private const string Violations = """
        using System;
        using System.IO;
        using System.Runtime.InteropServices;
        using System.Xml;
        using Rendlio.Report;

        namespace Rendlio.Ooxml;

        internal static class Sut
        {
            internal static void Spawn() => System.Diagnostics.Process.Start("cmd");

            internal static object Net() => typeof(System.Net.Http.HttpClient);

            internal static XmlReader Open(Stream part) => XmlReader.Create(part);

            internal static int Stamp() => DateTime.Now.Year;

            internal static Guid Name() => Guid.NewGuid();

            internal static void Record(ReportBuilder report) =>
                report.Add("F-SEC-zip-guard", FeatureStatus.Rendered);

            internal static int Interop()
            {
                [DllImport("native")]
                static extern int Inner();

                return Inner();
            }
        }
        """;

    /// <summary>The allowlisted P/Invoke of FS-12 §13 — legal in <c>Rendlio.Text</c> only.</summary>
    private const string NativeInterop = """
        using System.Runtime.InteropServices;

        namespace Rendlio.Text;

        internal static class Sut
        {
            [DllImport("native")]
            internal static extern int Version();
        }
        """;

    /// <summary>Every live rule, as the type that reports it.</summary>
    private static readonly Type[] LiveAnalyzers =
    [
        typeof(BannedApiAnalyzer),
        typeof(NonDeterminismAnalyzer),
        typeof(FeatureIdAnalyzer),
        typeof(UnguardedXmlAnalyzer),
    ];

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public async Task Every_verdict_is_the_same_under_any_current_culture(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            ShouldBeARealCulture(CultureInfo.CurrentCulture);

            // Enforced: an engine assembly still gets every rule.
            (await RunAsync(new BannedApiAnalyzer(), Engine)).Length.ShouldBe(3);
            (await RunAsync(new NonDeterminismAnalyzer(), Engine)).Length.ShouldBe(2);
            (await RunAsync(new FeatureIdAnalyzer(), Engine))
                .ShouldBeSingleError("RENDLIO003", "spec/features.yaml");
            (await RunAsync(new UnguardedXmlAnalyzer(), Engine))
                .ShouldBeSingleError("RENDLIO005", "'System.Xml.XmlReader.Create'");

            // Allowlisted: "Rendlio.Text" still matches, so the P/Invoke stays legal.
            (await AnalyzerHarness.RunAsync(new BannedApiAnalyzer(), "Rendlio.Text", NativeInterop))
                .ShouldBeEmpty();

            // Exempt: the ".Tests" suffix still matches, so nothing is reported.
            foreach (Type analyzer in LiveAnalyzers)
            {
                (await RunAsync(New(analyzer), "Rendlio.Ooxml.Tests")).ShouldBeEmpty(analyzer.Name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public async Task The_message_text_is_the_same_in_any_culture(string culture)
    {
        // The rationale a message quotes is not a localisable resource and the API it names is an
        // identifier, so neither may move with the culture the message is formatted in. Errors that
        // read differently per machine are harder to grep for than the rule is worth.
        var formatted = new CultureInfo(culture);
        ShouldBeARealCulture(formatted);

        foreach (Type analyzer in LiveAnalyzers)
        {
            ImmutableArray<Diagnostic> diagnostics = await RunAsync(New(analyzer), Engine);

            diagnostics.ShouldNotBeEmpty(analyzer.Name);
            foreach (Diagnostic diagnostic in diagnostics)
            {
                diagnostic.GetMessage(formatted)
                    .ShouldBe(diagnostic.GetMessage(CultureInfo.InvariantCulture));
            }
        }
    }

    [Theory]
    [InlineData(typeof(BannedApiAnalyzer))]
    [InlineData(typeof(NonDeterminismAnalyzer))]
    [InlineData(typeof(FeatureIdAnalyzer))]
    [InlineData(typeof(UnguardedXmlAnalyzer))]
    public async Task Analysing_the_same_input_twice_reports_exactly_the_same_diagnostics(Type analyzer)
    {
        // Determinism is a product feature (FS-00 §3 R4), and every analyzer here calls
        // EnableConcurrentExecution — so the order Roslyn hands the diagnostics back in is not
        // guaranteed, but the set, the spans and the messages are. A rule that reported a violation
        // only sometimes would fail a build only sometimes.
        string[] first = Fingerprint(await RunAsync(New(analyzer), Engine));
        string[] second = Fingerprint(await RunAsync(New(analyzer), Engine));

        first.ShouldNotBeEmpty();
        second.ShouldBe(first);

        static string[] Fingerprint(ImmutableArray<Diagnostic> diagnostics) =>
            [
                .. diagnostics
                    .Select(diagnostic => string.Create(
                        CultureInfo.InvariantCulture,
                        $"{diagnostic.Id} {diagnostic.Location.GetLineSpan()} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}"))
                    .Order(StringComparer.Ordinal),
            ];
    }

    [Theory]
    [InlineData(typeof(BannedApiAnalyzer))]
    [InlineData(typeof(NonDeterminismAnalyzer))]
    [InlineData(typeof(FeatureIdAnalyzer))]
    [InlineData(typeof(UnguardedXmlAnalyzer))]
    public void Initialize_rejects_a_null_context(Type analyzer)
    {
        // Every override documents this <exception>, and Initialize is public on a public sealed
        // type: it is part of the surface a Roslyn host calls.
        ArgumentNullException thrown =
            Should.Throw<ArgumentNullException>(() => New(analyzer).Initialize(null!));

        thrown.ParamName.ShouldBe("context");
    }

    /// <summary>
    /// Runs one analyzer over <see cref="Violations"/>. The <c>Rendlio.Report</c> stand-in goes in
    /// with it because RENDLIO003's finding needs the <c>[FeatureId]</c> contract to exist; the
    /// other three rules simply find nothing in that file.
    /// </summary>
    private static Task<ImmutableArray<Diagnostic>> RunAsync(DiagnosticAnalyzer analyzer, string assemblyName) =>
        AnalyzerHarness.RunAsync(analyzer, assemblyName, ReportContractSource.Text, Violations);

    private static DiagnosticAnalyzer New(Type analyzer) =>
        (DiagnosticAnalyzer)(Activator.CreateInstance(analyzer)
            ?? throw new InvalidOperationException($"{analyzer.Name} has no parameterless constructor."));

    /// <summary>
    /// Proves the culture carries real data rather than being an invariant stand-in wearing its
    /// name. Both cultures used here write 1.5 with a comma; the invariant culture writes a dot.
    /// </summary>
    private static void ShouldBeARealCulture(CultureInfo culture) =>
        1.5.ToString(culture).ShouldBe(
            "1,5",
            $"'{culture.Name}' carries invariant data — InvariantGlobalization is not switched off "
            + "for this project, so every culture assertion here would be vacuous.");
}
