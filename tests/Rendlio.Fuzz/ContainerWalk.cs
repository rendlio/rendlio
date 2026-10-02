using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// The body of the <c>OoxmlPackage</c> target — FS-12 §14.1's <c>fuzz-zip</c> row, input "raw
/// container bytes". Drives the guarded ZIP/OPC walk of FS-12 §3 end to end: sniff, central
/// directory, entry-count cap, part-name validation, duplicate detection, then every part
/// inflated under the per-entry / total / ratio counters and read to completion.
/// </summary>
/// <remarks>
/// Deliberately stops at the container boundary: part bytes are drained, never parsed. Keeping
/// the XML out means a crash filed against this target is a crash in the walker, and the
/// part-bytes targets stay the place XML findings are attributed to.
/// </remarks>
internal static class ContainerWalk
{
    /// <summary>Walks one candidate container.</summary>
    /// <param name="container">The raw bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void Exercise(Stream container, ResourceLimits limits)
    {
        // A fresh governor per iteration: AFL's persistent mode reuses the process, and a
        // governor carries the run's deadline and its watchdog timer, so sharing one across
        // iterations would make the later ones fail for the earlier ones' elapsed time.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);
        using var package = GuardedPackage.Open(container, governor);

        foreach (OpcPart part in package.Parts)
        {
            using MemoryStream bytes = package.OpenPart(part);
            Drain(bytes);
        }
    }

    /// <summary>Reads a part to the end so nothing about the inflate is left unobserved.</summary>
    /// <param name="part">The decompressed part.</param>
    private static void Drain(Stream part)
    {
        Span<byte> buffer = stackalloc byte[512];
        while (part.Read(buffer) > 0)
        {
        }
    }
}
