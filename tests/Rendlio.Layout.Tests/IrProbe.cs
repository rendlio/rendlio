using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Runs <see cref="IrValidator"/> over loose ops by wrapping them in the smallest valid document
/// FS-08 §3 admits.
/// <para>
/// The asset's paths are checked against the IR's own validator rather than against a second
/// opinion about the same grammar, because the point of the check is that these paths survive the
/// gate they will actually meet at emit time. <see cref="IrValidator"/> only takes a whole document,
/// so the test needs a carrier — and the carrier has to be valid itself, or every finding would be
/// about the wrapper.
/// </para>
/// </summary>
internal static class IrProbe
{
    /// <summary>A well-formed 64-character lowercase-hex digest; content irrelevant to these tests.</summary>
    private const string ZeroSha256 = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>Validates <paramref name="ops"/> on one page and returns every finding.</summary>
    /// <param name="ops">The ops to check.</param>
    /// <returns>Findings in walk order; empty when the ops satisfy FS-08 §7.</returns>
    internal static IReadOnlyList<IrValidationError> Validate(IReadOnlyList<IrOp> ops) =>
        IrValidator.Validate(new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", ZeroSha256, true, null),
            [],
            [],
            [new IrPage(612.0, 792.0, ops)])).Errors;

    /// <summary>Validates a single op.</summary>
    /// <param name="op">The op to check.</param>
    /// <returns>Findings in walk order; empty when the op satisfies FS-08 §7.</returns>
    internal static IReadOnlyList<IrValidationError> Validate(IrOp op) => Validate([op]);
}
