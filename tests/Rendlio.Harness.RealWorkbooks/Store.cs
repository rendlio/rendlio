using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// Where the workbooks lie that are not in the repository; <c>groups.json</c> in the store. A folder that is not a
/// whole path is one inside the store.
/// </summary>
/// <param name="Corpus">The public test workbooks: a folder each, with <c>workbook.*</c> and <c>meta.yaml</c>.</param>
/// <param name="Gallery">Templates saved from Excel's gallery, or null. They become counts and nothing else.</param>
/// <param name="Private">Somebody's own workbooks, or null. Counts as well.</param>
/// <param name="Hard">Our own hard workbooks, or null: a folder each, with Excel's PDF beside the workbook.</param>
internal sealed record GroupFolders(string? Corpus, string? Gallery, string? Private, string? Hard = null);

/// <summary>The two folders outside the repository that hold what must not go into it.</summary>
/// <param name="Root">
/// What is made once and used by everybody on the computer: where the workbooks lie, Excel's PDFs of them.
/// </param>
/// <param name="Output">
/// What a run makes: our PDFs, the pictures, the page to look at. A folder for each checkout, so that two
/// that are measured at the same time do not write over each other.
/// </param>
internal sealed record Store(string Root, string Output)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The workbooks that are ours.</summary>
    internal static string Fixtures => Path.Combine(HarnessRepoPaths.Root, "spec", "fixtures", "REAL");

    /// <summary>Where the table is published.</summary>
    internal static string Benchmarks => Path.Combine(HarnessRepoPaths.Root, "data", "benchmarks");

    /// <summary>What a person saw first in the workbooks that may be named.</summary>
    internal static string PublicReasons =>
        Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", "reasons.json");

    /// <summary>The same for the others.</summary>
    internal string PrivateReasons => Path.Combine(Root, "reasons.json");

    /// <summary>Which hard workbooks there are: the list that is in the repository in their place.</summary>
    internal static IReadOnlyDictionary<string, string> HardSums =>
        Read<Dictionary<string, string>>(Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", "hard.json")) ?? [];

    internal string Templates => Path.Combine(Root, "templates");

    internal string Plan => Path.Combine(Output, "plan.json");

    internal string LookPage => Path.Combine(Output, "index.html");

    /// <summary>What a run says, as a page: a run on GitHub shows it.</summary>
    internal string Summary => Path.Combine(Output, "summary.md");

    internal string ExcelFolder(string id) => Path.Combine(Root, "excel", id);

    internal string OurFolder(string id) => Path.Combine(Output, "ours", id);

    /// <summary>The numbers of the workbooks that are only counted: which one has which, by its SHA-256.</summary>
    private string Numbers => Path.Combine(Root, "numbers.json");

    /// <summary>Reads <c>groups.json</c>.</summary>
    /// <exception cref="StoreException">
    /// It is not there, or a folder it names is not. A store that is mistyped, or on a drive that is not there
    /// today, would otherwise be a store with fewer workbooks, and the number one over other files.
    /// </exception>
    internal GroupFolders Folders()
    {
        string file = Path.Combine(Root, "groups.json");
        GroupFolders folders = Read<GroupFolders>(file)
            ?? throw new StoreException("There is no " + file + ". It says where the workbooks lie; {} in it means: only our own.");
        folders = new GroupFolders(Whole(folders.Corpus), Whole(folders.Gallery), Whole(folders.Private), Whole(folders.Hard));
        foreach (string folder in new[] { folders.Corpus, folders.Gallery, folders.Private, folders.Hard }.OfType<string>())
        {
            if (!Directory.Exists(folder))
            {
                throw new StoreException(file + " names a folder that is not there: " + folder);
            }
        }

        return folders;

        string? Whole(string? folder) => folder is null ? null : Path.Combine(Root, folder);
    }

    /// <summary>
    /// Gives each file a number that stays its own: whatever is written about "G-13" is about the same
    /// workbook when another file has come into the folder.
    /// </summary>
    /// <param name="letter">The letter of the group.</param>
    /// <param name="hashes">The SHA-256 of its files, in the order new ones are numbered in.</param>
    /// <returns>Their numbers, in the same order.</returns>
    internal IReadOnlyList<string> Number(string letter, IReadOnlyList<string> hashes)
    {
        ArgumentNullException.ThrowIfNull(hashes);

        SortedDictionary<string, string> known = new(Read<Dictionary<string, string>>(Numbers) ?? [], StringComparer.Ordinal);

        // Only those of this letter: a file that lies in two folders is counted in both groups.
        var ids = known.Where(pair => pair.Key.StartsWith(letter + "-", StringComparison.Ordinal))
            .ToDictionary(static pair => pair.Value, static pair => pair.Key, StringComparer.Ordinal);
        int last = ids.Values
            .Select(static id => int.Parse(id.AsSpan(2), CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0)
            .Max();

        var numbers = new List<string>(hashes.Count);
        int before = known.Count;
        foreach (string hash in hashes)
        {
            if (!ids.TryGetValue(hash, out string? id))
            {
                id = letter + "-" + (++last).ToString("00", CultureInfo.InvariantCulture);
                known[id] = hash;
                ids[hash] = id;
            }

            numbers.Add(id);
        }

        if (known.Count > before)
        {
            Write(Numbers, known);
        }

        return numbers;
    }

    internal static T? Read<T>(string path)
        where T : class =>
        File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Json) : null;

    internal static void Write<T>(string path, T value) =>
        WriteText(path, JsonSerializer.Serialize(value, Json) + "\n");

    internal static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    internal static string Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}

/// <summary>The store is not what it has to be; the message says what to do.</summary>
internal sealed class StoreException(string message) : Exception(message);
