using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The sentence FS-09 prints to whoever converts a workbook holding an angled cell, held to the
/// claim it makes rather than to the words it makes it in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the detail needs a test of its own.</b>
/// <see cref="CellContentLayout.RotationUnsupportedDetail"/> is not a comment: FS-09 serializes it
/// into the compatibility report of every conversion that meets <c>@textRotation</c> in 1–180, so
/// it is customer-facing prose. The only assertion it had was
/// <see cref="RotationFixtureTests.Every_angled_cell_is_reported_unsupported_once_and_no_W3xxx_is_raised"/>'s
/// <c>rotation.Detail.ShouldBe(CellContentLayout.RotationUnsupportedDetail)</c> — the emitted detail
/// against the constant it is emitted from, which is true whatever the constant says. That assertion
/// is the right one for its own question (the report carries this detail and not another), and it
/// leaves the text itself pinned by nothing.
/// </para>
/// <para>
/// It has already cost the shipped report a false sentence once. The detail used to assert that
/// "no producer-side glyph-outline API exists to flatten from"; RE-1003 landed one, and the claim
/// went false with no line of this module changing and nothing going red. The repair was to make
/// the sentence a claim about what this pass <em>consumes</em> — the constant's own remarks say so
/// normatively — because that is a claim this assembly can keep true by itself. It can, while
/// something checks it; these two tests are that check, and neither is worth much without the
/// other. The first pins that the clause is still the consumption one, so the second is still
/// measuring the claim the report makes. The second derives that claim from the compiled module
/// rather than taking the prose's word for it.
/// </para>
/// <para>
/// <b>The second goes red when §8.6 step 5 lands, and that is the point.</b> Flattening an angled
/// run means consuming <see cref="Rendlio.Text.GlyphOutlineSource"/> from here, and at that moment
/// this detail says the opposite of the truth: the cell is no longer drawn upright, the deviation
/// is no longer <c>unsupported</c>, and what the sheet owes is FS-03's <b>W3017</b> instead. So the
/// change that wires the producer in is made to be the change that comes back to this file.
/// </para>
/// </remarks>
public sealed class RotationReportDetailTests
{
    /// <summary>
    /// The clause the shipped sentence has to keep making, in the form that makes it checkable
    /// here: about this release's layout stage, not about what the repository contains.
    /// </summary>
    private const string ConsumptionClause = "this release's layout stage consumes none";

    /// <summary>
    /// FS-06 §8's outline producer — the type whose consumption from this assembly is exactly what
    /// would falsify <see cref="ConsumptionClause"/>. Named as a string rather than through
    /// <c>typeof</c> because the question is whether this module's metadata mentions it at all,
    /// which a <c>typeof</c> in this test project cannot answer.
    /// </summary>
    private const string OutlineProducer = "Rendlio.Text.GlyphOutlineSource";

    /// <summary>
    /// Two types this module demonstrably consumes from the very assembly the outline producer
    /// lives in — <c>TextShaper</c> is a field of <see cref="CellContentLayout"/> itself and
    /// <c>FontMeasurement</c> is FS-03 §2.1 step 3's max-digit width. They are the must-pass
    /// control: a reader that returned nothing, or that read some other file, would otherwise be
    /// indistinguishable from a module that consumes no outlines, and this test would be green for
    /// the wrong reason forever.
    /// </summary>
    private static readonly string[] MustBeReferenced =
    [
        "Rendlio.Text.TextShaper",
        "Rendlio.Text.FontMeasurement",
    ];

    [Fact]
    public void The_shipped_detail_claims_what_this_pass_consumes_rather_than_what_the_tree_holds()
    {
        // This is a transcription, deliberately, and it is load-bearing rather than decorative: the
        // test below derives the truth of ONE clause, and if the sentence is rewritten to claim
        // something else — an absence in the tree, most of all, which is the shape that already
        // went false once — then that derivation is still green and no longer about anything the
        // customer is told. Rewriting the sentence has to come through here.
        string detail = CellContentLayout.RotationUnsupportedDetail;

        detail.Contains(ConsumptionClause, StringComparison.Ordinal).ShouldBeTrue(
            $"FS-09 prints this detail to whoever converts a workbook with an angled cell, and "
            + $"'{ConsumptionClause}' is the clause "
            + $"{nameof(The_consumption_clause_is_true_of_the_compiled_module)} derives. A sentence "
            + "that claims what the repository holds rather than what this pass consumes is the one "
            + "that went false when RE-1003 landed the producer; if the wording has to move, move "
            + "that test with it. Detail now reads: " + detail);

        // And the two ends of the seam the sentence is about, so a reader of a failure here can see
        // which section owes what without opening the FS: §8.6 step 5 is the flattening that is not
        // done, FS-06 is who provides what it would be done from.
        detail.Contains("FS-03 §8.6 step 5", StringComparison.Ordinal).ShouldBeTrue(detail);
        detail.Contains("FS-06", StringComparison.Ordinal).ShouldBeTrue(detail);
    }

    [Fact]
    public void The_consumption_clause_is_true_of_the_compiled_module()
    {
        // Metadata rather than source text, because the claim is about consumption and the source
        // of this module names the producer twice on purpose — a <see cref> in the constant's
        // remarks and one in the pass's own summary, both of which a grep cannot tell from a call.
        // A type reference row is written when a type is USED, so a `using` alone does not put one
        // there and a doc comment cannot.
        HashSet<string> referenced = TypeReferencesOfTheCompiledLayoutModule();

        foreach (string control in MustBeReferenced)
        {
            referenced.Contains(control).ShouldBeTrue(
                $"'{control}' is consumed by this module, so its absence from the type-reference "
                + "table means this test read the wrong file or read it wrongly — not that the "
                + $"module consumes no outlines. {referenced.Count} type reference(s) were read "
                + $"from '{CompiledLayoutModule}'.");
        }

        referenced.Contains(OutlineProducer).ShouldBeFalse(
            $"{nameof(CellContentLayout)}.{nameof(CellContentLayout.RotationUnsupportedDetail)} is "
            + $"printed into every compatibility report for an angled cell and says '{ConsumptionClause}', "
            + $"but this module now consumes '{OutlineProducer}'. If FS-03 §8.6 step 5 has landed, "
            + "the detail is no longer true: an angled run emitted as outlines is not `unsupported`, "
            + "it is FS-03's W3017 once per sheet with a count. Replace the detail rather than "
            + "this assertion.");

        // The same claim once more, one step wider, so a second producer under another name does
        // not walk past a check written against one string.
        string[] outlineShaped = referenced
            .Where(static name => name.StartsWith("Rendlio.Text.", StringComparison.Ordinal))
            .Where(static name => name.Contains("Outline", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

        outlineShaped.ShouldBeEmpty(
            "This module consumes an outline-shaped type from Rendlio.Text: "
            + string.Join(", ", outlineShaped)
            + $". The shipped detail says '{ConsumptionClause}'.");
    }

    /// <summary>
    /// The file the derivation reads. One expression, used by the reader and by the control's own
    /// failure message, so a message can never name a file the reader did not open — which is the
    /// one situation the control exists for.
    /// </summary>
    private static string CompiledLayoutModule => typeof(CellContentLayout).Assembly.Location;

    /// <summary>
    /// Every type this module's IL references, as <c>Namespace.Name</c>, read from the assembly the
    /// test run actually loaded.
    /// </summary>
    /// <returns>The referenced type names, ordinally compared.</returns>
    private static HashSet<string> TypeReferencesOfTheCompiledLayoutModule()
    {
        CompiledLayoutModule.ShouldNotBeNullOrEmpty(
            "The layout assembly has no file location, so its metadata cannot be read; this test "
            + "would otherwise report an empty reference table as a module that consumes nothing.");

        using FileStream file = File.OpenRead(CompiledLayoutModule);
        using var portableExecutable = new PEReader(file);
        MetadataReader metadata = portableExecutable.GetMetadataReader();

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (TypeReferenceHandle handle in metadata.TypeReferences)
        {
            TypeReference reference = metadata.GetTypeReference(handle);
            string containing = metadata.GetString(reference.Namespace);
            string name = metadata.GetString(reference.Name);

            // A nested type's row carries an empty namespace and resolves through its declaring
            // type's row; the simple name is kept either way, so a nested producer is still visible
            // to the wider check above.
            names.Add(containing.Length == 0 ? name : containing + "." + name);
        }

        return names;
    }
}
