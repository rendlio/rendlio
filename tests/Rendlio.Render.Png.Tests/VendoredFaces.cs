using System.Collections.Concurrent;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The twenty-six faces FS-06 §2 bundles, by repository path, each with the em its <c>head</c>
/// table declares and the bound its family's platform scalers round within.
/// </summary>
/// <remarks>
/// <para>
/// The em is transcribed from <c>tests/Rendlio.Text.Tests/FontMetricsTests.Vendored</c> — which
/// reads it out of the committed binaries' own tables — rather than read off the face here, so a
/// reader that read the wrong field is caught against a copy it did not produce.
/// </para>
/// <para>
/// <b>Every bundled face, not a sample of the families.</b> FS-07 OPEN-14 measured two ems —
/// Carlito's 2048, on which both platform scalers land exactly once snapped, and Caladea's 1000, on
/// which FreeType's 26.6 fixed point does not — and until ADR-018 those were the only two families
/// in the tree, so eight faces were every bundled face. ADR-018 brought five more families and the
/// list here grew with them: a Segoe UI workbook now resolves to Selawik and a Times New Roman one
/// to Liberation Serif, which makes those the faces most workbooks actually reach, and a per-face
/// census that walked only the original eight would have left them unread by the reader FS-07 §11
/// rasterises through.
/// </para>
/// </remarks>
public static class VendoredFaces
{
    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

    /// <summary>The Calibri-compatible family: four faces, 2048 design units per em.</summary>
    internal static readonly Face[] Carlito =
    [
        new("Carlito-Regular", 2048),
        new("Carlito-Bold", 2048),
        new("Carlito-Italic", 2048),
        new("Carlito-BoldItalic", 2048),
    ];

    /// <summary>The Cambria-compatible family: four faces, 1000 design units per em.</summary>
    internal static readonly Face[] Caladea =
    [
        new("Caladea-Regular", 1000),
        new("Caladea-Bold", 1000),
        new("Caladea-Italic", 1000),
        new("Caladea-BoldItalic", 1000),
    ];

    /// <summary>The Arial-compatible family (ADR-018): four faces, 2048 design units per em.</summary>
    internal static readonly Face[] LiberationSans =
    [
        new("LiberationSans-Regular", 2048),
        new("LiberationSans-Bold", 2048),
        new("LiberationSans-Italic", 2048),
        new("LiberationSans-BoldItalic", 2048),
    ];

    /// <summary>The Times-compatible family (ADR-018): four faces, 2048 design units per em.</summary>
    internal static readonly Face[] LiberationSerif =
    [
        new("LiberationSerif-Regular", 2048),
        new("LiberationSerif-Bold", 2048),
        new("LiberationSerif-Italic", 2048),
        new("LiberationSerif-BoldItalic", 2048),
    ];

    /// <summary>The Courier-compatible family (ADR-018): four faces, 2048 design units per em.</summary>
    internal static readonly Face[] LiberationMono =
    [
        new("LiberationMono-Regular", 2048),
        new("LiberationMono-Bold", 2048),
        new("LiberationMono-Italic", 2048),
        new("LiberationMono-BoldItalic", 2048),
    ];

    /// <summary>
    /// The Segoe UI-compatible family (ADR-018): an upright weight pair and no italic, 2048 design
    /// units per em. The one bundled family that does not ship all four styles.
    /// </summary>
    internal static readonly Face[] Selawik =
    [
        new("Selawik-Regular", 2048),
        new("Selawik-Bold", 2048),
    ];

    /// <summary>The Georgia-compatible family (ADR-018): four faces, 2048 design units per em.</summary>
    internal static readonly Face[] Gelasio =
    [
        new("Gelasio-Regular", 2048),
        new("Gelasio-Bold", 2048),
        new("Gelasio-Italic", 2048),
        new("Gelasio-BoldItalic", 2048),
    ];

    /// <summary>Every bundled face, in FS-06 §2's family order.</summary>
    internal static readonly Face[] All =
    [
        .. Carlito,
        .. Caladea,
        .. LiberationSans,
        .. LiberationSerif,
        .. LiberationMono,
        .. Selawik,
        .. Gelasio,
    ];

    /// <summary>
    /// The face FS-06 §1 step 6 ends at and §6 step 7 draws a missing glyph from — so the one whose
    /// <c>.notdef</c> is what a reader of a Rendlio page actually sees.
    /// </summary>
    internal static Face LastResort => Carlito[0];

    /// <summary>
    /// The bundled faces whose <c>.notdef</c> record has no contours, so that gid 0 draws nothing
    /// in either back-end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Eight of the twenty-six, all from families ADR-018 added: an empty <c>.notdef</c> is a
    /// perfectly legal <c>glyf</c> record and upstream Liberation and Selawik ship one. It is
    /// pinned as a list rather than left to be discovered because two published behaviours turn on
    /// it. FS-06 §6 step 7 draws a missing glyph from the <b>last-resort</b> font and
    /// <see cref="LastResort"/> is not in this list, so what a reader sees is unaffected — that is
    /// the load-bearing half. And FS-07 §7 row 5 fills gid 0's outline as a path under PdfA2b
    /// rather than referencing <c>.notdef</c>; a face in this list has no outline to fill, which is
    /// the W7004-and-<c>unsupported</c> branch <c>PdfContentWriter</c> already carries for it
    /// (FS-07 OPEN-19).
    /// </para>
    /// <para>
    /// A re-vendoring that changes this set changes which of those branches a document takes, so it
    /// is asserted rather than assumed: <c>SharedOutlineReaderTests</c> holds the tree to exactly
    /// this list, in both directions.
    /// </para>
    /// </remarks>
    internal static readonly string[] EmptyNotdef =
    [
        "LiberationSans-Italic",
        "LiberationSans-BoldItalic",
        "LiberationSerif-Regular",
        "LiberationSerif-Bold",
        "LiberationSerif-Italic",
        "LiberationSerif-BoldItalic",
        "Selawik-Regular",
        "Selawik-Bold",
    ];

    /// <summary>Theory rows over the Carlito faces, by name.</summary>
    /// <returns>One row per face.</returns>
    public static IEnumerable<object[]> CarlitoRows() => Carlito.Select(static face => new object[] { face.Name });

    /// <summary>Theory rows over every bundled face, by name.</summary>
    /// <returns>One row per face.</returns>
    public static IEnumerable<object[]> AllRows() => All.Select(static face => new object[] { face.Name });

    /// <summary>Finds a face by the name a theory row carries.</summary>
    /// <param name="name">The file stem, e.g. <c>Carlito-Regular</c>.</param>
    /// <returns>The face.</returns>
    internal static Face Named(string name) =>
        All.Single(face => string.Equals(face.Name, name, StringComparison.Ordinal));

    /// <summary>One bundled face.</summary>
    /// <param name="Name">The file stem under <c>src/Rendlio.Text/Assets/Fonts/</c>.</param>
    /// <param name="UnitsPerEm">Its <c>head.unitsPerEm</c>, transcribed.</param>
    internal sealed record Face(string Name, int UnitsPerEm)
    {
        /// <summary>The face's path, repository-relative.</summary>
        internal string RepositoryPath => "src/Rendlio.Text/Assets/Fonts/" + Name + ".ttf";

        /// <summary>Whether this face's <c>.notdef</c> record has no contours.</summary>
        internal bool NotdefIsEmpty => EmptyNotdef.Contains(Name, StringComparer.Ordinal);

        /// <summary>The face's bytes, read once per process.</summary>
        internal byte[] Bytes => Cache.GetOrAdd(
            Name,
            _ => File.ReadAllBytes(SpecFixtures.RepositoryPath(RepositoryPath)));

        /// <inheritdoc/>
        public override string ToString() => Name;
    }
}
