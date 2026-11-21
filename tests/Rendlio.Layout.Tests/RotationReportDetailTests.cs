using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The sentence FS-09 prints to whoever converts a workbook whose angled cell could not be
/// flattened, held to the claim it makes rather than to the words it makes it in — and, beside it,
/// the one fact about this module that makes FS-03 §8.6 step 5 landed rather than merely described.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the detail needs a test of its own.</b>
/// <see cref="CellContentLayout.RotationNoOutlinesDetail"/> is not a comment: FS-09 serializes it
/// into the compatibility report of every conversion whose angled cell resolved to a face with no
/// TrueType outlines, so it is user-facing prose. An assertion holding the emitted detail against
/// the constant it is emitted from is true whatever the constant says, and leaves the text itself
/// pinned by nothing.
/// </para>
/// <para>
/// <b>It has already cost the shipped report a false sentence twice, each time from a change
/// elsewhere.</b> The detail first asserted that "no producer-side glyph-outline API exists to
/// flatten from"; RE-1003 landed one and the claim went false with no line of this module changing.
/// It was then rewritten as a claim about what this pass <em>consumes</em> — true until RE-1007
/// consumed it, which is this change. The third wording is the first that cannot be outlived by
/// somebody else's commit: it is about <b>the face this cell's text resolved to</b>, and a cell that
/// earns the entry establishes it by itself.
/// </para>
/// <para>
/// <b>The metadata check is now the other way round, and it is the load-bearing one.</b> Before step
/// 5 landed it proved this module referenced no outline producer; now it proves it does. That is the
/// difference between a module whose <em>documentation</em> says an angled run is flattened and one
/// whose IL calls the producer — the shape a rewrite of the prose alone would leave green.
/// </para>
/// </remarks>
public sealed class RotationReportDetailTests
{
    /// <summary>
    /// The clause the shipped sentence has to keep making, in the form that makes it checkable:
    /// about the face this cell resolved to, not about the tree and not about this release.
    /// </summary>
    private const string FaceClause = "the face this cell's text resolved to";

    /// <summary>
    /// The two clauses the detail must NOT make again. Each was the shipped wording once and each
    /// was falsified by a commit in another module, which is exactly the failure mode this file
    /// exists to stop happening a third time.
    /// </summary>
    private static readonly string[] OutlivableClaims =
    [
        "no producer-side glyph-outline API exists",
        "this release's layout stage consumes none",
    ];

    /// <summary>
    /// FS-06 §13's outline producer — the type whose consumption from this assembly is what makes
    /// §8.6 step 5 real. Named as a string rather than through <c>typeof</c> because the question is
    /// whether this module's metadata mentions it, which a <c>typeof</c> in this test project cannot
    /// answer.
    /// </summary>
    private const string OutlineProducer = "Rendlio.Text.GlyphOutlineSource";

    /// <summary>
    /// Two types this module demonstrably consumes from the very assembly the outline producer
    /// lives in — <c>TextShaper</c> is a field of <see cref="CellContentLayout"/> itself and
    /// <c>FontMeasurement</c> is FS-03 §2.1 step 3's max-digit width. They are the must-pass
    /// control: a reader that returned nothing, or that read some other file, would otherwise be
    /// indistinguishable from a module that consumes what it should, and the assertion below would
    /// be red for the wrong reason.
    /// </summary>
    private static readonly string[] MustBeReferenced =
    [
        "Rendlio.Text.TextShaper",
        "Rendlio.Text.FontMeasurement",
    ];

    [Fact]
    public void The_shipped_detail_claims_what_the_face_carries_rather_than_what_the_tree_holds()
    {
        // A transcription, deliberately, and load-bearing rather than decorative: the report's
        // sentence is checkable only while it makes a claim a cell settles. A wording that goes back
        // to describing the repository, or this release, is the shape that has already gone false
        // twice, and rewriting it has to come through here.
        string detail = CellContentLayout.RotationNoOutlinesDetail;

        detail.Contains(FaceClause, StringComparison.Ordinal).ShouldBeTrue(
            $"FS-09 prints this detail to whoever converts a workbook whose angled cell could not be "
            + $"flattened, and '{FaceClause}' is what makes it a claim about that cell rather than "
            + "about the tree or about this release. Detail now reads: " + detail);

        foreach (string outlived in OutlivableClaims)
        {
            detail.Contains(outlived, StringComparison.Ordinal).ShouldBeFalse(
                $"'{outlived}' was the shipped wording once and a commit in another module made it "
                + "false. The detail is about the face, and only about the face. Detail now reads: "
                + detail);
        }

        // And the two ends of the seam the sentence is about, so a reader of a failure here can see
        // which section owes what without opening the FS: §8.6 step 5 is the flattening, FS-06 §13
        // is the producer whose limit this cell hit.
        detail.Contains("FS-03 §8.6 step 5", StringComparison.Ordinal).ShouldBeTrue(detail);
        detail.Contains("FS-06 §13", StringComparison.Ordinal).ShouldBeTrue(detail);

        // FS-06 OPEN-17 is the row that owns the limit and names the remedy (a charstring reader),
        // so the report points at it rather than leaving the reader to find it.
        detail.Contains("FS-06 OPEN-17", StringComparison.Ordinal).ShouldBeTrue(detail);
    }

    [Fact]
    public void The_compiled_module_really_does_consume_the_outline_producer()
    {
        // Metadata rather than source text, because the claim is about consumption and the source of
        // this module names the producer several times in prose — a <see cref> reads exactly like a
        // call to a grep. A type-reference row is written when a type is USED, so a `using` alone
        // does not put one there and a doc comment cannot.
        HashSet<string> referenced = TypeReferencesOfTheCompiledLayoutModule();

        foreach (string control in MustBeReferenced)
        {
            referenced.Contains(control).ShouldBeTrue(
                $"'{control}' is consumed by this module, so its absence from the type-reference "
                + "table means this test read the wrong file or read it wrongly — not that the "
                + $"module fails to consume outlines. {referenced.Count} type reference(s) were read "
                + $"from '{CompiledLayoutModule}'.");
        }

        referenced.Contains(OutlineProducer).ShouldBeTrue(
            $"FS-03 §8.6 step 5 flattens an angled run to fillPath ops from the glyph outlines FS-06 "
            + $"§13 provides, and this module no longer references '{OutlineProducer}'. Documentation "
            + "and a golden of upright text can both be consistent with a pass that never asks for an "
            + "outline; this is the assertion that cannot be. If step 5 has been withdrawn, the "
            + "report owes the `unsupported` arm back for every angled cell — not just for a face "
            + "with no outlines — and this file changes with it.");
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
            // type's row; the simple name is kept either way.
            names.Add(containing.Length == 0 ? name : containing + "." + name);
        }

        return names;
    }
}
