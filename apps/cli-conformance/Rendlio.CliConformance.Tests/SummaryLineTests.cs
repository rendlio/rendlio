using System.Text.Json;

namespace Rendlio.CliConformance.Tests;

/// <summary>
/// FS-10 §6's stderr summary line, and the one thing about it this seam can hold across both
/// binaries: the product name it opens with.
/// </summary>
/// <remarks>
/// <para>CONFORMANCE.md's header makes FS-10 the authority for the CLI contract where the two
/// disagree, and FS-10 §6 spells this line out — <c>Rendlio Sheets 0.3.1 → invoice.pdf (7 pages,
/// 262 ms)</c> — at the end of every convert and diagnose. §2's rows read the report, the exit code
/// and the streams' shape; none of them reads what that line says. So the product name a user
/// actually meets on their terminal was the one display surface that could be reverted to the
/// brand-alone name with the whole repo still green. The report's own <c>engine.name</c> is held
/// three times over — the schema's <c>const</c>, the serializer that writes it, and
/// <see cref="SchemaValidatorSelfTests"/>, whose engine-name mutation fails outright if a real
/// report stops carrying the name — and the banner beside it was held nowhere.</para>
/// <para>The expected name is read from the report schema rather than typed here. That gives the
/// assertion a source which is not the binary under test, and it holds the two surfaces to each
/// other instead of to two independent transcriptions that could drift apart while both stay
/// green. The schema is already consumed verbatim from the engine lane (CONFORMANCE.md §1 standing
/// assertion 1), so this reaches nowhere new.</para>
/// <para>Binary-agnostic, and deliberately not a §2 row: FS-10 §6 governs the real CLI exactly as
/// it governs the stub, so this runs against both with no <see cref="RealLegGaps"/> entry. Only
/// the name is asserted, because everything after it legitimately differs — the stub prints its
/// own version and a <c>(stub)</c> marker. ASCII only, for the reason
/// <see cref="CliUnderTest.Run"/> documents: the line's arrow does not survive the Windows OEM
/// round trip, and the name does.</para>
/// </remarks>
[Trait("Row", "summary")]
public sealed class SummaryLineTests
{
    [Theory]
    [InlineData("convert")]
    [InlineData("diagnose")]
    public void The_stderr_summary_opens_with_the_product_name_the_report_schema_fixes(string command)
    {
        string product = SchemaEngineName();
        string brand = product.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];

        // Two self-checks, because both halves below are satisfied trivially by a degenerate name.
        // An absent const would make every line start with the empty string; a single-word const —
        // the brand on its own, which FS-00 §2 forbids as a product name — would make the sweep
        // assert that a `Rendlio …` line starts with `Rendlio`, which every revert also satisfies.
        product.ShouldNotBeNullOrWhiteSpace();
        brand.ShouldNotBe(
            product,
            "The schema's engine.name const is a single word. FS-00 §2 fixes the product display "
                + "name as \"Rendlio Sheets\" and reserves the bare brand for the family umbrella, "
                + "so a one-word const is itself the defect — and it would leave the sweep below "
                + "unable to tell the two apart.");

        using var scratch = ScratchDirectory.ForRow($"FS10-6-{command}");
        string input = RepoPaths.Fixture(Fixtures.Valid);
        string reportPath = scratch.File("report.json");

        string[] arguments = string.Equals(command, "convert", StringComparison.Ordinal)
            ? Invocations.C1(input, scratch.File("out.pdf"), reportPath)
            : Invocations.C4(input, reportPath);

        CliUnderTest.Result run = CliUnderTest.Run(arguments);

        string[] branded =
        [
            .. run.StdErr
                .Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.StartsWith(brand, StringComparison.Ordinal)),
        ];

        branded.ShouldNotBeEmpty(
            $"'{run.CommandLine}' wrote no stderr line beginning with '{brand}'. FS-10 §6 ends "
                + "every convert and diagnose with a summary line that opens with the product "
                + $"name, and --quiet was not passed. Full stderr:{Environment.NewLine}{run.StdErr}");

        foreach (string line in branded)
        {
            line.ShouldStartWith(
                product,
                Case.Sensitive,
                $"'{run.CommandLine}' wrote the FS-10 §6 summary as \"{line}\". The schema's "
                    + $"engine.name const fixes the product name as \"{product}\"; this line names "
                    + $"\"{brand}\" alone, which FS-00 §2 reserves for the brand umbrella and "
                    + "forbids as a product name. The report and the banner are the same name in "
                    + "two places and move together.");
        }
    }

    /// <summary>
    /// The product display name, read from <c>engine.name</c>'s <c>const</c> in the committed
    /// report schema.
    /// </summary>
    /// <returns>The name the schema fixes.</returns>
    private static string SchemaEngineName()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(RepoPaths.ReportSchema));

        string? name = schema.RootElement
            .GetProperty("properties")
            .GetProperty("engine")
            .GetProperty("properties")
            .GetProperty("name")
            .GetProperty("const")
            .GetString();

        return name ?? string.Empty;
    }
}
