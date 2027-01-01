using Rendlio.Ooxml;
using IRecalcEngine = Rendlio.Recalc.IRecalcEngine;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §5 diagnose pipeline: the conversion itself, over the sheets a conversion prints, with the
/// document dropped. Its report therefore says what the conversion's says, and ends with the same exit
/// code, because both come from one run of the same stages.
/// </summary>
/// <remarks>
/// What differs is stated in the report itself: <c>mode</c> is <c>diagnose</c>, <c>pages.count</c> is 0 and
/// no sheet row carries <c>pages</c>, because nothing was written, and the <c>rendered</c> occurrences are
/// listed, which a conversion leaves out (FS-09 §6).
/// </remarks>
public static class WorkbookInspection
{
    /// <summary>The pipeline for a workbook on disk.</summary>
    /// <param name="path">The container's path.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <remarks>
    /// The path is a parameter of the pipeline rather than of <see cref="ConversionRequest"/>,
    /// because FS-10 §7.1 keeps stream endpoints out of the options echo and the request carries
    /// no paths at all.
    /// </remarks>
    public static ConversionPipeline ForFile(string path) => ForFile(path, engineFactory: null);

    /// <summary>
    /// <see cref="ForFile(string)"/> with FS-11 §2.7's engine source named, for the reason
    /// <see cref="WorkbookConversion.ForFile(string, ConversionDestination, Func{IRecalcEngine})"/> gives.
    /// </summary>
    /// <param name="path">The container's path.</param>
    /// <param name="engineFactory">FS-11 §4's engine. <see langword="null"/> is the shipped composition.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    internal static ConversionPipeline ForFile(string path, Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return For(governor => GuardedPackage.Open(path, governor), engineFactory);
    }

    /// <summary>The pipeline for a container a caller opens itself — FS-14's library path.</summary>
    /// <param name="open">
    /// Opens the container under the run's governor. Called once, and its result is disposed by the
    /// pipeline.
    /// </param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    public static ConversionPipeline For(Func<ResourceGovernor, GuardedPackage> open) =>
        For(open, engineFactory: null);

    /// <summary><see cref="For(Func{ResourceGovernor, GuardedPackage})"/> with FS-11 §2.7's engine source named.</summary>
    /// <param name="open">Opens the container under the run's governor.</param>
    /// <param name="engineFactory">FS-11 §4's engine. <see langword="null"/> is the shipped composition.</param>
    /// <returns>A pipeline for <see cref="ConversionEngine.Convert"/>.</returns>
    internal static ConversionPipeline For(
        Func<ResourceGovernor, GuardedPackage> open,
        Func<IRecalcEngine?>? engineFactory)
    {
        ArgumentNullException.ThrowIfNull(open);

        return WorkbookConversion.For(
            open,
            static () => throw new InvalidOperationException("A run that writes nothing reads its input once."),
            ConversionDestination.Nowhere,
            engineFactory);
    }
}
