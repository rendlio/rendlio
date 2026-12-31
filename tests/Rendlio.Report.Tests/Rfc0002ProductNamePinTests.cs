using System.Text.Json;

namespace Rendlio.Report.Tests;

/// <summary>
/// The lockstep <c>docs/rfc/0002-a2-product-name-vs-pinned-strings.md</c> left behind. URS Addendum
/// A2 renamed a string this repo pins normatively — compat-report <c>engine.name</c> — and the pin
/// was older than the addendum, so the two disagreed. RFC-0002 stated the conflict and asked for a
/// ruling; it was ruled <b>A0</b> on 2026-10-18 and applied at every site in one change. This class
/// pins the ruled value.
/// <para>
/// The schema's <c>const</c> and what the serializer writes are two places, and they have to say the same.
/// </para>
/// </summary>
public sealed partial class Rfc0002ProductNamePinTests
{
    private const string Rfc = "docs/rfc/0002-a2-product-name-vs-pinned-strings.md";

    /// <summary>
    /// The value the schema's <c>const</c> admits and the engine emits, as ruled (RFC-0002 §2.5's
    /// option A0). A literal rather than a read-through, so that a revert of the ruling reds here
    /// instead of quietly re-agreeing with itself at every derived site.
    /// </summary>
    private const string PinnedEngineName = "Rendlio Sheets";

    /// <summary>What a reader of any failure below needs to be told, once.</summary>
    private const string Ruling =
        "RFC-0002 asked whether Addendum A2's product display name reaches this string. It was "
        + "ruled A0 on 2026-10-18 and applied at every site in one change, so a site that "
        + "disagrees with the others is a half-applied revert rather than a rename — and the schema "
        + "`const` is a validator constraint on a published document, so moving one side alone is a "
        + "ruling on a family contract (FS-00 §14) made by commit. The ruling, the fact it turned "
        + "on, and the applied state site by site are in " + Rfc + " §6.";

    private static JsonDocument Schema { get; } =
        JsonDocument.Parse(File.ReadAllText(RepoPaths.CompatReportSchema));

    /// <summary>
    /// The site that made this a versioned-API question rather than a rename: <c>const</c> is a
    /// validator constraint on a document published at a <c>$id</c> URL, so rewriting it in place
    /// changed what <c>compat-report/v1</c> means without changing its version. A0 was ruled on the
    /// measured basis that no consumer holds such a document (RFC-0002 §6.1); this pin is what the
    /// ruled value is worth if that basis is ever revisited — a second in-place rewrite should have
    /// to argue with a test, not just with a reviewer.
    /// </summary>
    [Fact]
    public void The_schema_pins_the_engine_name_the_ruling_settled()
    {
        SchemaEngineNameConst().ShouldBe(PinnedEngineName, Ruling);
    }

    /// <summary>
    /// The engine side of the same pin. Read from the compiled constant rather than from the source
    /// text: <see cref="EngineInfo.Name"/> is what
    /// <see cref="CompatibilityReportSerializer"/> writes into every report, so this is the value
    /// consumers actually receive.
    /// </summary>
    [Fact]
    public void The_constant_the_serializer_emits_is_the_value_the_schema_pins()
    {
        EngineInfo.Name.ShouldBe(
            SchemaEngineNameConst(),
            "The engine emits an `engine.name` the committed schema rejects, so every report it "
            + "writes now fails validation against its own contract. " + Ruling);
    }

    /// <summary>Reads the schema's <c>engine.name</c> <c>const</c>.</summary>
    /// <returns>The pinned value.</returns>
    private static string SchemaEngineNameConst() =>
        Schema.RootElement
            .GetProperty("properties")
            .GetProperty("engine")
            .GetProperty("properties")
            .GetProperty("name")
            .GetProperty("const")
            .GetString()!;
}
