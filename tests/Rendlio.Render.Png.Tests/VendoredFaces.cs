using System.Collections.Concurrent;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// The eight faces FS-06 §2 bundles, by repository path, each with the em its <c>head</c> table
/// declares.
/// </summary>
/// <remarks>
/// The em is transcribed from <c>tests/Rendlio.Text.Tests/CarlitoTables.cs</c> and
/// <c>CaladeaTables.cs</c> rather than read off the face, so a reader that read the wrong field is
/// caught against a copy it did not produce. The two families are the two cases FS-07 OPEN-13
/// measured: Carlito's 2048-unit em, on which both platform scalers land exactly once snapped, and
/// Caladea's 1000-unit em, on which FreeType's 26.6 fixed point does not — which is why the row
/// reads <c>glyf</c> itself and why every face here is walked, not only the fixture's.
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

    /// <summary>Every bundled face.</summary>
    internal static readonly Face[] All = [.. Carlito, .. Caladea];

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

        /// <summary>The face's bytes, read once per process.</summary>
        internal byte[] Bytes => Cache.GetOrAdd(
            Name,
            _ => File.ReadAllBytes(SpecFixtures.RepositoryPath(RepositoryPath)));

        /// <inheritdoc/>
        public override string ToString() => Name;
    }
}
