using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>What became of one workbook in the page-1 table.</summary>
internal static class FirstPageOutcomes
{
    /// <summary>Both sides have a document or the engine should have had one: the row has a number.</summary>
    internal const string Compared = "compared";

    /// <summary>Excel prints nothing of this workbook and neither does the engine.</summary>
    internal const string NothingToPrint = "nothing to print";

    /// <summary>Excel does not open or export the workbook, so there is nothing to compare with.</summary>
    internal const string NotInExcel = "not in Excel";

    /// <summary>The comparison itself could not be made; the run's log says why.</summary>
    internal const string NotMeasured = "not measured";
}

/// <summary>One row of the page-1 table (FS-13 §3.2).</summary>
/// <param name="Id">The corpus id.</param>
/// <param name="Outcome">One of <see cref="FirstPageOutcomes"/>.</param>
/// <param name="Likeness">Page 1 against Excel's page 1, 0 to 100, or null without a comparison.</param>
/// <param name="ExcelPages">How many pages Excel prints, or null when it was not asked or did not answer.</param>
/// <param name="Pages">How many pages the engine prints, or null when it was not asked.</param>
/// <param name="WordsMissing">
/// Words and numbers of Excel's document that are not in the engine's, or on its page 1 and not to be read.
/// </param>
/// <param name="WordsExtra">Words and numbers of the engine's document that are not in Excel's.</param>
/// <param name="Band">RUBRIC §6's band, or null when the file has none.</param>
/// <param name="ReasonKind">One of <see cref="FirstReasons.All"/>, or null when nothing differs.</param>
/// <param name="Reason">The first difference in one sentence, or null.</param>
internal sealed record FirstPageRow(
    string Id,
    string Outcome,
    double? Likeness,
    int? ExcelPages,
    int? Pages,
    int? WordsMissing,
    int? WordsExtra,
    string? Band,
    string? ReasonKind,
    string? Reason)
{
    /// <summary>A row without a comparison.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="outcome">What became of it.</param>
    /// <param name="reason">Why, or null.</param>
    /// <returns>The row.</returns>
    internal static FirstPageRow Without(string id, string outcome, string? reason) =>
        new(id, outcome, null, null, null, null, null, null, null, reason);

    /// <summary>The row of a compared file.</summary>
    /// <param name="id">The corpus id.</param>
    /// <param name="facts">What page 1 showed.</param>
    /// <param name="band">RUBRIC §6's band, or null for a file of which page 1 alone was compared.</param>
    /// <returns>The row.</returns>
    internal static FirstPageRow Of(string id, FirstPageFacts facts, char? band) =>
        new(
            id,
            FirstPageOutcomes.Compared,
            facts.Likeness,
            facts.ExcelPages,
            facts.Pages,
            facts.WordsMissing,
            facts.WordsExtra,
            band?.ToString(),
            facts.Reason?.Kind,
            facts.Reason?.Text);
}

/// <summary>The numbers of one group of files, and nothing that names one.</summary>
/// <param name="Files">How many files the run was asked about.</param>
/// <param name="Compared">How many have a number.</param>
/// <param name="Likeness">The mean of those numbers, to one decimal, or null over none.</param>
/// <param name="SamePages">How many print as many pages as Excel.</param>
/// <param name="EveryWord">How many hold every word and number Excel prints, and no other.</param>
/// <param name="Acceptable">How many RUBRIC §5 accepts.</param>
/// <param name="NothingToPrint">Files neither side prints anything of.</param>
/// <param name="NotInExcel">Files Excel does not open or export.</param>
/// <param name="NotMeasured">Files the comparison failed on.</param>
internal sealed record FirstPageSummary(
    int Files,
    int Compared,
    double? Likeness,
    int SamePages,
    int EveryWord,
    int Acceptable,
    int NothingToPrint,
    int NotInExcel,
    int NotMeasured)
{
    /// <summary>Counts a group.</summary>
    /// <param name="rows">Its rows.</param>
    /// <returns>The numbers.</returns>
    internal static FirstPageSummary Of(IReadOnlyList<FirstPageRow> rows)
    {
        double[] numbers = [.. rows.Where(static row => row.Likeness is not null).Select(static row => row.Likeness!.Value)];
        return new FirstPageSummary(
            rows.Count,
            Count(rows, FirstPageOutcomes.Compared),
            numbers.Length == 0 ? null : Mean(numbers),
            rows.Count(static row => row.Outcome == FirstPageOutcomes.Compared && row.ExcelPages == row.Pages),
            rows.Count(static row => row.WordsMissing == 0 && row.WordsExtra == 0),
            rows.Count(static row => row.Band is "A" or "B"),
            Count(rows, FirstPageOutcomes.NothingToPrint),
            Count(rows, FirstPageOutcomes.NotInExcel),
            Count(rows, FirstPageOutcomes.NotMeasured));
    }

    /// <summary>A mean as the table prints it.</summary>
    /// <param name="numbers">At least one number.</param>
    /// <returns>The mean, to one decimal.</returns>
    internal static double Mean(IReadOnlyCollection<double> numbers) =>
        Math.Round(numbers.Sum() / numbers.Count, 1, MidpointRounding.AwayFromZero);

    private static int Count(IReadOnlyList<FirstPageRow> rows, string outcome) =>
        rows.Count(row => string.Equals(row.Outcome, outcome, StringComparison.Ordinal));
}

/// <summary>How many files differ first for one kind of reason.</summary>
/// <param name="Kind">One of <see cref="FirstReasons.All"/>.</param>
/// <param name="Files">How many compared files.</param>
internal sealed record FirstPageReasonCount(string Kind, int Files);

/// <summary>The page-1 table of one run (FS-13 §3.2).</summary>
/// <param name="SchemaVersion"><c>1</c>.</param>
/// <param name="Engine">The engine's version.</param>
/// <param name="Excel">The Excel build and channel the PDFs come from.</param>
/// <param name="FontProfile">The FS-13 §2.5 font profile.</param>
/// <param name="State">The content of main it was measured on (<see cref="MainState.Number"/>), or null.</param>
/// <param name="Summary">The public files in numbers.</param>
/// <param name="Private">
/// The confidential files in numbers, or null when the run read none. Numbers only: FS-13 §1.6 lets
/// nothing else about them leave the store.
/// </param>
/// <param name="Reasons">The first reasons of the public files, most frequent first.</param>
/// <param name="Files">One row per public file, by id.</param>
internal sealed record FirstPageTable(
    int SchemaVersion,
    string Engine,
    string Excel,
    string FontProfile,
    string? State,
    FirstPageSummary Summary,
    FirstPageSummary? Private,
    IReadOnlyList<FirstPageReasonCount> Reasons,
    IReadOnlyList<FirstPageRow> Files)
{
    /// <summary>The table for programs.</summary>
    internal const string JsonFileName = "page-1.json";

    /// <summary>The same table for people.</summary>
    internal const string MarkdownFileName = "page-1.md";

    /// <summary>Where the published table lies, from the repo root.</summary>
    internal const string PublishedDirectory = "data/benchmarks";

    /// <summary>What a run is held against when nothing else is asked for.</summary>
    internal const string Published = "the published table";

    /// <summary>A run of one's own, taken before a change.</summary>
    internal const string Earlier = "the earlier run";

    /// <summary>Composes a table.</summary>
    /// <param name="engine">The engine's version; build metadata after a <c>+</c> is left out.</param>
    /// <param name="baseline">Excel's build and channel.</param>
    /// <param name="profile">The font profile.</param>
    /// <param name="rows">The public rows.</param>
    /// <param name="confidential">The confidential rows, of which only the numbers are kept.</param>
    /// <param name="state">The content of main it was measured on, or null.</param>
    /// <returns>The table.</returns>
    internal static FirstPageTable Compose(
        string engine,
        OracleBaseline baseline,
        string profile,
        IReadOnlyList<FirstPageRow> rows,
        IReadOnlyList<FirstPageRow> confidential,
        string? state = null)
    {
        FirstPageRow[] files = [.. rows.OrderBy(static row => row.Id, StringComparer.Ordinal)];
        return new FirstPageTable(
            1,
            engine.Split('+')[0],
            baseline.Directory,
            profile,
            state,
            FirstPageSummary.Of(files),
            confidential.Count == 0 ? null : FirstPageSummary.Of(confidential),
            [
                .. files
                    .Where(static row => row.ReasonKind is not null)
                    .GroupBy(static row => row.ReasonKind!, StringComparer.Ordinal)
                    .Select(static group => new FirstPageReasonCount(group.Key, group.Count()))
                    .OrderByDescending(static reason => reason.Files)
                    .ThenBy(static reason => Array.IndexOf(FirstReasons.All, reason.Kind)),
            ],
            files);
    }

    /// <summary>The table as <see cref="JsonFileName"/> holds it.</summary>
    /// <returns>UTF-8 text with LF line ends and one at the end.</returns>
    internal string ToJson() =>
        JsonSerializer.Serialize(this, FirstPageTableJson.Context.FirstPageTable)
            .Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";

    /// <summary>Reads a written table.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The table, or null when the text is not one.</returns>
    internal static FirstPageTable? Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, FirstPageTableJson.Context.FirstPageTable);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The table as <see cref="MarkdownFileName"/> holds it.</summary>
    /// <returns>Markdown with LF line ends and one at the end.</returns>
    internal string ToMarkdown()
    {
        var text = new StringBuilder();
        Line(text, "# Page 1 against Excel's page 1");
        Line(text);
        Line(text, "Written by `harness score`, never by hand. Rendlio Sheets " + Engine + ", fonts `" + FontProfile
            + "`, against the PDFs of Excel " + Excel + "."
            + (State is null ? string.Empty : " State of the source: `" + State + "` ([what that is](schema.md#the-state))."));
        Line(text);
        Line(text, "**Alike** goes from 0 to 100: of everything that is on the two sheets, how much is the same in"
            + " the same place. 100 is Excel's own page, 0 is an empty sheet or a page whose content stands"
            + " somewhere else. White paper does not count.");
        Line(text);
        Line(text, "| | Files |");
        Line(text, "|---|---:|");
        Line(text, "| Compared | " + Number(Summary.Compared) + " |");
        Line(text, "| **Alike, on average** | **" + Decimal(Summary.Likeness) + "** |");
        Line(text, "| As many pages as Excel | " + Number(Summary.SamePages) + " |");
        Line(text, "| Every word and number there, and no other | " + Number(Summary.EveryWord) + " |");
        Line(text, "| Acceptable by [the rubric](../../docs/RUBRIC.md) | " + Number(Summary.Acceptable) + " |");
        Line(text, "| Nothing to print, in Excel and here | " + Number(Summary.NothingToPrint) + " |");
        Line(text, "| Not opened by Excel | " + Number(Summary.NotInExcel) + " |");
        Line(text, "| Not measured | " + Number(Summary.NotMeasured) + " |");
        Line(text);

        // The rubric reads the text of the PDF, and whether its verdict and the page agree is a question of its own.
        FirstPageRow[] accepted = [.. Files.Where(static row => row.Band is "A" or "B")];
        int hardlyAlike = accepted.Count(static row => row.Likeness < 25.0);
        int lacking = accepted.Count(static row => row.WordsMissing > 0);
        if (hardlyAlike + lacking > 0)
        {
            Line(text, "Of the acceptable files " + Number(hardlyAlike) + " are less than 25 alike, and in " + Number(lacking)
                + " a word or number is missing, cut off or covered. The rubric does not notice a nearly empty page whose few words"
                + " stand in the wrong place, so read the two together.");
            Line(text);
        }

        if (Private is { } counts)
        {
            Line(text, "Confidential files, in numbers only: " + Sentence(counts) + ".");
            Line(text);
        }

        Line(text, "## Where page 1 first differs");
        Line(text);
        Line(text, "Read from the top left. Everything after the first difference is usually its consequence.");
        Line(text);
        Line(text, "| First difference | Files |");
        Line(text, "|---|---:|");
        foreach (FirstPageReasonCount reason in Reasons)
        {
            Line(text, "| " + reason.Kind + " | " + Number(reason.Files) + " |");
        }

        Line(text);
        Line(text, "## The files");
        Line(text);
        Line(text, "Words: missing / too many, over the whole document. A word of page 1 that Excel shows whole and we"
            + " cut off or cover is missing.");
        Line(text);
        Line(text, "| File | Alike | Pages | Excel's | Words | Band | First difference |");
        Line(text, "|---|---:|---:|---:|---:|---|---|");
        foreach (FirstPageRow row in Files)
        {
            Line(text, "| " + row.Id + " | " + Decimal(row.Likeness) + " | " + Number(row.Pages) + " | "
                + Number(row.ExcelPages) + " | " + Words(row) + " | " + (row.Band ?? "-") + " | "
                + Cell(Difference(row)) + " |");
        }

        return text.ToString();
    }

    /// <summary>
    /// The change from another table to this one, over the files both of them compared: the mean before and after,
    /// and every file that is less alike by its name.
    /// </summary>
    /// <param name="before">The other table.</param>
    /// <param name="than">What it is called.</param>
    /// <returns>The lines for a person; one line when the two share no compared file.</returns>
    internal IReadOnlyList<string> Against(FirstPageTable before, string than = Published)
    {
        ArgumentNullException.ThrowIfNull(before);

        var earlier = before.Files
            .Where(static row => row.Likeness is not null)
            .ToDictionary(static row => row.Id, StringComparer.Ordinal);
        (FirstPageRow Was, FirstPageRow Is)[] both =
        [
            .. Files
                .Where(row => row.Likeness is not null && earlier.ContainsKey(row.Id))
                .Select(row => (earlier[row.Id], row)),
        ];

        if (both.Length == 0)
        {
            return ["no file of this run is in " + than];
        }

        (FirstPageRow Was, FirstPageRow Is)[] better =
            [.. both.Where(static pair => pair.Is.Likeness > pair.Was.Likeness)
                .OrderByDescending(static pair => pair.Is.Likeness - pair.Was.Likeness)];
        (FirstPageRow Was, FirstPageRow Is)[] worse =
            [.. both.Where(static pair => pair.Is.Likeness < pair.Was.Likeness)
                .OrderByDescending(static pair => pair.Was.Likeness - pair.Is.Likeness)];

        List<string> lines =
        [
            "before -> after, over " + Number(both.Length) + " files: alike "
                + Decimal(FirstPageSummary.Mean([.. both.Select(static pair => pair.Was.Likeness!.Value)])) + " -> "
                + Decimal(FirstPageSummary.Mean([.. both.Select(static pair => pair.Is.Likeness!.Value)]))
                + ", same number of pages " + Number(both.Count(static pair => pair.Was.Pages == pair.Was.ExcelPages))
                + " -> " + Number(both.Count(static pair => pair.Is.Pages == pair.Is.ExcelPages))
                + ", acceptable " + Number(both.Count(static pair => pair.Was.Band is "A" or "B")) + " -> "
                + Number(both.Count(static pair => pair.Is.Band is "A" or "B")),
        ];
        Moved(lines, "better", better, named: 10);
        Moved(lines, "worse", worse, named: worse.Length);
        return lines;
    }

    /// <summary>What is worse than in another table, a line for each file; what makes <c>--no-worse</c> red.</summary>
    /// <remarks>
    /// Page 1 may lose what nobody sees (<see cref="PageLikeness.Unseen"/>). A page, a word or a band may not be
    /// lost at all, and a file that was compared has to be compared again. A file of which neither side printed
    /// anything has to stay that way. One that Excel does not open cannot be worse.
    /// </remarks>
    /// <param name="before">The other table.</param>
    /// <param name="everything">Whether this run was asked about all files, so that one it does not have is missing.</param>
    /// <returns>The lines, by id; none when nothing is worse.</returns>
    internal IReadOnlyList<string> Worse(FirstPageTable before, bool everything)
    {
        ArgumentNullException.ThrowIfNull(before);

        var earlier = before.Files
            .Where(static row => row.Outcome is FirstPageOutcomes.Compared or FirstPageOutcomes.NothingToPrint)
            .ToDictionary(static row => row.Id, StringComparer.Ordinal);
        List<string> lines = [];
        foreach (FirstPageRow row in Files)
        {
            if (earlier.TryGetValue(row.Id, out FirstPageRow? was) && Losses(was, row) is { Count: > 0 } losses)
            {
                lines.Add(row.Id + ": " + string.Join(", ", losses));
            }
        }

        if (everything)
        {
            lines.AddRange(earlier.Keys.Except(Files.Select(static row => row.Id), StringComparer.Ordinal)
                .Select(static id => id + ": is in the table and was not there to be measured"));
        }

        return lines;
    }

    /// <summary>The numbers in one line.</summary>
    /// <param name="counts">The numbers.</param>
    /// <returns>The line, without a full stop.</returns>
    internal static string Sentence(FirstPageSummary counts) =>
        Number(counts.Compared) + " of " + Number(counts.Files) + " compared, alike "
            + Decimal(counts.Likeness) + " on average, " + Number(counts.SamePages) + " with as many pages as Excel, "
            + Number(counts.EveryWord) + " with every word and no other, " + Number(counts.Acceptable)
            + " acceptable; " + Number(counts.NothingToPrint) + " with nothing to print, "
            + Number(counts.NotInExcel) + " not opened by Excel, " + Number(counts.NotMeasured) + " not measured";

    private static List<string> Losses(FirstPageRow was, FirstPageRow now)
    {
        if (now.Outcome == FirstPageOutcomes.NothingToPrint)
        {
            // Excel prints nothing of it either, so there is nothing left that could be wrong.
            return [];
        }

        if (was.Outcome == FirstPageOutcomes.NothingToPrint)
        {
            return ["printed nothing, as Excel does, and now: " + (now.Reason ?? now.Outcome)];
        }

        if (now.Outcome != FirstPageOutcomes.Compared)
        {
            return [now.Outcome + ", and the table has a number"];
        }

        List<string> losses = [];
        if (PageLikeness.IsWorse(was.Likeness ?? 0.0, now.Likeness ?? 0.0))
        {
            losses.Add("page 1 " + Decimal(was.Likeness) + " -> " + Decimal(now.Likeness));
        }

        if (Off(now) > Off(was))
        {
            losses.Add("pages " + Number(was.Pages) + " -> " + Number(now.Pages) + " (Excel " + Number(now.ExcelPages) + ")");
        }

        if (now.WordsMissing + now.WordsExtra > was.WordsMissing + was.WordsExtra)
        {
            losses.Add("words missing or too many " + Number(was.WordsMissing + was.WordsExtra) + " -> "
                + Number(now.WordsMissing + now.WordsExtra));
        }

        if (string.CompareOrdinal(now.Band, was.Band) > 0)
        {
            losses.Add("band " + was.Band + " -> " + now.Band);
        }

        return losses;

        static int Off(FirstPageRow row) => Math.Abs((row.Pages ?? 0) - (row.ExcelPages ?? 0));
    }

    private static void Moved(List<string> lines, string word, (FirstPageRow Was, FirstPageRow Is)[] pairs, int named)
    {
        if (pairs.Length == 0)
        {
            return;
        }

        lines.Add("  " + Number(pairs.Length) + " " + word + ": "
            + string.Join(", ", pairs.Take(named).Select(static pair =>
                pair.Is.Id + " " + Decimal(pair.Was.Likeness) + " -> " + Decimal(pair.Is.Likeness)))
            + (pairs.Length > named ? ", ..." : string.Empty));
    }

    private static string Difference(FirstPageRow row) =>
        row.Outcome == FirstPageOutcomes.Compared
            ? row.Reason ?? "-"
            : row.Outcome + (row.Reason is null ? string.Empty : ": " + row.Reason);

    private static string Words(FirstPageRow row) =>
        row.WordsMissing is null ? "-" : Number(row.WordsMissing) + " / " + Number(row.WordsExtra);

    // A cell of a Markdown table ends at a bar, and a word out of a workbook may hold one, or anything
    // else Markdown or HTML would act on.
    private static string Cell(string text)
    {
        var cell = new StringBuilder(text.Length);
        foreach (char character in text)
        {
            if (character is '|' or '\\' or '`' or '*' or '_' or '<' or '>' or '[' or ']' or '~' or '&')
            {
                cell.Append('\\');
            }

            cell.Append(char.IsControl(character) ? ' ' : character);
        }

        return cell.ToString();
    }

    private static string Number(int? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? "-";

    private static string Decimal(double? value) =>
        value?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-";

    private static void Line(StringBuilder text, string line = "") => text.Append(line).Append('\n');
}

/// <summary>Source-generated serialisation of the table.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(FirstPageTable))]
internal sealed partial class FirstPageTableJson : JsonSerializerContext
{
    /// <summary>The context every call uses.</summary>
    internal static FirstPageTableJson Context => Default;
}
