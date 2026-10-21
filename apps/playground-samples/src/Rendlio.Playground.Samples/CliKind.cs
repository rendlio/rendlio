namespace Rendlio.Playground.Samples;

/// <summary>
/// Which binary the gallery was produced by, and therefore whether the document says out loud that
/// it is not real output.
/// </summary>
/// <remarks>
/// <para>The same seam the conformance suite uses — <c>CLI_UNDER_TEST_KIND</c>, deliberately
/// outside the <c>RENDLIO_*</c> family, which belongs to the engine (FS-00 §2). The values are
/// that variable's: <c>stub</c> and <c>real</c>.</para>
/// <para><b><see cref="Stub"/> is the default, and the default is the conservative one.</b> Until
/// swap day the binary in the worker image is the contract stub, whose PDF is a placeholder
/// document honest to the byte about being one. A gallery produced from it must never be shown as
/// real output on the public site, so an unset variable marks the document rather than leaving it
/// unmarked: a forgotten export would otherwise publish stub renders as product screenshots.</para>
/// </remarks>
internal enum CliKind
{
    /// <summary>The contract stub (<c>apps/stub-cli</c>). Marks the gallery as placeholder output.</summary>
    Stub,

    /// <summary>The real engine CLI. Produces an unmarked gallery — swap day, coordinated with B1.</summary>
    Real,
}

/// <summary>Parsing for <see cref="CliKind"/>, and the names it is spelled with.</summary>
internal static class CliKinds
{
    /// <summary>The environment variable the kind is read from when no flag is given.</summary>
    internal const string EnvironmentVariable = "CLI_UNDER_TEST_KIND";

    /// <summary>The spelling of <see cref="CliKind.Stub"/>.</summary>
    internal const string StubName = "stub";

    /// <summary>The spelling of <see cref="CliKind.Real"/>.</summary>
    internal const string RealName = "real";

    /// <summary>Parses a kind name.</summary>
    /// <param name="value">The name, or <see langword="null"/>/empty for the default.</param>
    /// <returns>The kind; <see cref="CliKind.Stub"/> when nothing was configured.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is neither known name.</exception>
    internal static CliKind Parse(string? value) => value switch
    {
        null or "" => CliKind.Stub,
        StubName => CliKind.Stub,
        RealName => CliKind.Real,
        _ => throw new ArgumentException(
            $"'{value}' is not a CLI kind; {EnvironmentVariable} takes '{StubName}' or '{RealName}'",
            nameof(value)),
    };
}
