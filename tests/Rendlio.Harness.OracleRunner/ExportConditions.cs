using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// What Excel has to be told about one workbook so that its PDF does not depend on the day or on the
/// computer it was made on (FS-13 §2.2 rules 4 and 5).
/// </summary>
/// <param name="StoredValues">
/// Whether a cell formula or a defined name reads the clock or draws a random number. Excel recalculates
/// such a cell every time it opens the file, so two exports of the same bytes print different values,
/// and the difference would be charged to an engine that prints the values the workbook was saved with.
/// These workbooks, and only these, are opened with calculation held. Every other one is calculated the
/// way Excel does for a person who opens it, which matters for files a program wrote without a single
/// stored result.
/// </param>
/// <param name="LetterSheets">
/// The sheets, counted from 1 in workbook order, that name no paper of their own. Excel prints a sheet
/// without a page setup on whatever paper the default printer happens to hold: A4 on one desk, Letter on
/// the next. The file format's own default is Letter, so these sheets are given it.
/// </param>
/// <remarks>
/// A conditional format that calls <c>TODAY()</c> stores no value, so there is nothing to hold it to. It
/// is asked about the day of the export on both sides instead, which is the sidecar's <c>day</c>.
/// </remarks>
internal sealed partial record ExportConditions(bool StoredValues, IReadOnlyList<int> LetterSheets)
{
    /// <summary>A workbook that needs neither.</summary>
    internal static ExportConditions None { get; } = new(false, []);

    /// <summary>Reads one workbook.</summary>
    /// <param name="workbookPath">Absolute path of the workbook.</param>
    /// <returns>
    /// Its conditions; <see cref="None"/> for a file that is not a readable package, because whether it
    /// opens at all is Excel's to say.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbookPath"/> is null.</exception>
    internal static ExportConditions Of(string workbookPath)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);

        try
        {
            Dictionary<string, string> parts = Parts(workbookPath);
            return new ExportConditions(
                parts.Values.Any(static part =>
                    Formula().Matches(part).Any(static formula => Clock().IsMatch(formula.Value))),
                Unstated(parts));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or XmlException)
        {
            return None;
        }
    }

    /// <summary>
    /// Whether an export would print a folder that names a person: the workbook asks for the folder it lies
    /// in, and that folder is inside a user's profile.
    /// </summary>
    /// <param name="workbookPath">Absolute path of the workbook.</param>
    /// <param name="profile">The user's profile directory.</param>
    /// <returns>Whether it must be exported from somewhere else (FS-13 §2.2 rule 7).</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Asked of the workbook, before there is a PDF to publish by mistake. A search through that PDF's bytes
    /// would find nothing: it holds its words as numbers of glyphs.
    /// </remarks>
    internal static bool PrintsPrivateFolder(string workbookPath, string profile)
    {
        ArgumentNullException.ThrowIfNull(workbookPath);
        ArgumentNullException.ThrowIfNull(profile);

        if (profile.Length == 0
            || !Path.GetFullPath(workbookPath).StartsWith(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile)) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return Parts(workbookPath).Values.Any(static part =>
                Margin().Matches(part).Any(static text => FolderField().IsMatch(text.Value))
                    || Formula().Matches(part).Any(static formula => FolderCall().IsMatch(formula.Value)));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Dictionary<string, string> Parts(string workbookPath)
    {
        using ZipArchive package = ZipFile.OpenRead(workbookPath);
        var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in package.Entries)
        {
            if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                using var reader = new StreamReader(entry.Open());
                parts["/" + entry.FullName.TrimStart('/')] = reader.ReadToEnd();
            }
        }

        return parts;
    }

    private static List<int> Unstated(Dictionary<string, string> parts)
    {
        string? workbook = parts.Keys.FirstOrDefault(static name =>
            name.EndsWith("/workbook.xml", StringComparison.OrdinalIgnoreCase));
        if (workbook is null)
        {
            return [];
        }

        string folder = workbook[..(workbook.LastIndexOf('/') + 1)];
        if (!parts.TryGetValue(folder + "_rels/workbook.xml.rels", out string? relations))
        {
            return [];
        }

        var targets = XDocument.Parse(relations).Descendants()
            .Where(static element => element.Name.LocalName == "Relationship")
            .GroupBy(static element => (string?)element.Attribute("Id") ?? string.Empty, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => (string?)group.First().Attribute("Target") ?? string.Empty,
                StringComparer.Ordinal);

        var unstated = new List<int>();
        int ordinal = 0;
        foreach (XElement sheet in XDocument.Parse(parts[workbook]).Descendants()
            .Where(static element => element.Name.LocalName == "sheet"))
        {
            ordinal++;
            string id = sheet.Attributes().FirstOrDefault(static attribute =>
                attribute.Name.LocalName == "id" && attribute.Name.Namespace != XNamespace.None)?.Value
                ?? string.Empty;
            if (!targets.TryGetValue(id, out string? target)
                || !parts.TryGetValue(
                    new Uri(new Uri("http://package" + folder), target).AbsolutePath,
                    out string? text))
            {
                continue;
            }

            // Code 1 is Letter itself. It is in the list because Excel does not always take it at its
            // word either, and giving a sheet the paper it names changes nothing.
            Match stated = Paper().Match(text);
            if (!stated.Success || int.Parse(stated.Groups[1].Value, CultureInfo.InvariantCulture) is 0 or 1)
            {
                unstated.Add(ordinal);
            }
        }

        return unstated;
    }

    // <f> is a cell's formula in every worksheet part and <definedName> is the workbook part's; a
    // conditional format's is <formula>, which neither alternative matches.
    [GeneratedRegex("<(?:\\w+:)?(?:f|definedName)(?:\\s[^>]*)?>[^<]*<", RegexOptions.CultureInvariant)]
    private static partial Regex Formula();

    [GeneratedRegex("\\b(?:TODAY|NOW|RAND|RANDBETWEEN|RANDARRAY)\\(", RegexOptions.CultureInvariant)]
    private static partial Regex Clock();

    [GeneratedRegex(
        "\\b(?:CELL\\(\\s*(?:\"|&quot;)filename|INFO\\(\\s*(?:\"|&quot;)directory)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FolderCall();

    [GeneratedRegex("<(?:\\w+:)?(?:odd|even|first)(?:Header|Footer)(?:\\s[^>]*)?>[^<]*<", RegexOptions.CultureInvariant)]
    private static partial Regex Margin();

    // Two ampersands are one that is printed, so only an odd one before the letter asks for the folder.
    [GeneratedRegex("(?<!&amp;)(?:&amp;&amp;)*&amp;Z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FolderField();

    [GeneratedRegex("<(?:\\w+:)?pageSetup\\s[^>]*?\\bpaperSize=\"([0-9]{1,9})\"", RegexOptions.CultureInvariant)]
    private static partial Regex Paper();
}
