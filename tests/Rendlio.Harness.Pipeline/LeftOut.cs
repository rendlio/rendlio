using System.Text.Json;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// The public test workbooks that the file from GitHub goes without, because of the rights of others or because they are
/// about private people. The published tables have them, because they are measured on the project's own computer; a run
/// over that file leaves them to it, and says so.
/// </summary>
/// <remarks>
/// The file names them itself, in <see cref="FileName"/>. So one that is missing and not named there is still missing,
/// and a computer with all of the workbooks has no such list and leaves none out.
/// </remarks>
internal static class LeftOut
{
    /// <summary>The list, beside <c>corpus/</c>: the ids and nothing else.</summary>
    internal const string FileName = "left-out.json";

    /// <summary>Which workbooks a run leaves to another computer.</summary>
    /// <param name="folder">The folder that holds <c>corpus/</c>.</param>
    /// <param name="published">The ids of the published table.</param>
    /// <param name="measured">The ids of this run. One that is named and there all the same is compared like any other.</param>
    /// <returns>The ids, in their order; none where there is no list.</returns>
    /// <exception cref="JsonException">The list is not one.</exception>
    internal static IReadOnlyList<string> Of(string folder, IEnumerable<string> published, IEnumerable<string> measured)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(measured);

        string file = Path.Combine(folder, FileName);
        return File.Exists(file)
            ?
            [
                .. (JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) ?? [])
                    .Intersect(published, StringComparer.Ordinal)
                    .Except(measured, StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ]
            : [];
    }

    /// <summary>What a run says of them.</summary>
    /// <param name="ids">The ids of <see cref="Of"/>.</param>
    /// <returns>One line.</returns>
    internal static string Said(IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        return "Not compared here, because the file from GitHub goes without them; they are measured on the project's own computer: "
            + string.Join(", ", ids);
    }
}
