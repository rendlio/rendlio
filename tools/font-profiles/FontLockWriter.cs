using System.Globalization;
using System.Text;

namespace Rendlio.Tools.FontProfiles;

/// <summary>
/// Writes a <c>fonts.lock.json</c> in the one canonical form this repo commits.
/// </summary>
/// <remarks>
/// <para>Hand-rolled rather than <c>JsonSerializer</c>, for the reason the compat-report serializer
/// is (FS-08 §6): the committed bytes are the contract. Two-space indent, ordinal row order, LF,
/// UTF-8 without a BOM, one trailing newline — so re-recording a profile on a machine whose
/// installs did not change produces a zero-line diff, and a one-line diff means one face moved.</para>
/// <para>No <c>ToString()</c> without a culture anywhere below. <c>InvariantGlobalization</c> is on
/// for executables, but the file is also written by a test project that switches it off, and a
/// size rendered as <c>1.234.567</c> under a German culture would be a lock nothing can read.</para>
/// </remarks>
internal static class FontLockWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Renders a lock as the exact text that is committed.</summary>
    /// <param name="fontLock">The lock to render.</param>
    /// <returns>The file's text, LF-terminated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fontLock"/> is null.</exception>
    internal static string Render(FontLock fontLock)
    {
        ArgumentNullException.ThrowIfNull(fontLock);

        var text = new StringBuilder();
        text.Append("{\n");
        text.Append("  \"schemaVersion\": ")
            .Append(fontLock.SchemaVersion.ToString(CultureInfo.InvariantCulture))
            .Append(",\n");
        text.Append("  \"profile\": ").Append(Quote(fontLock.Profile)).Append(",\n");
        text.Append("  \"state\": ").Append(Quote(FontLockReader.Token(fontLock.State))).Append(",\n");
        text.Append("  \"requiredFamilies\": ")
            .Append(Array(fontLock.RequiredFamilies.Order(StringComparer.Ordinal)))
            .Append(",\n");

        text.Append("  \"fonts\": [");
        List<FontLockEntry> rows = [.. fontLock.Fonts.OrderBy(static font => font.File, StringComparer.Ordinal)];
        if (rows.Count == 0)
        {
            text.Append("]\n");
        }
        else
        {
            text.Append('\n');
            for (int i = 0; i < rows.Count; i++)
            {
                Append(text, rows[i]);
                text.Append(i == rows.Count - 1 ? "\n" : ",\n");
            }

            text.Append("  ]\n");
        }

        text.Append("}\n");
        return text.ToString();
    }

    /// <summary>Writes a lock to disk in canonical form.</summary>
    /// <param name="path">Absolute path of the file to write.</param>
    /// <param name="fontLock">The lock.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    internal static void Write(string path, FontLock fontLock)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(fontLock);

        // WriteAllBytes rather than WriteAllText: the text writer would emit the host's newline on
        // Windows, and the repo is LF everywhere (.gitattributes). A CRLF lock reddens the Linux
        // format gate only — docs/DEVELOPMENT.md §6 row 6.
        File.WriteAllBytes(path, Utf8NoBom.GetBytes(Render(fontLock)));
    }

    private static void Append(StringBuilder text, FontLockEntry entry)
    {
        text.Append("    {\n");
        text.Append("      \"family\": ").Append(Quote(entry.Family)).Append(",\n");
        text.Append("      \"file\": ").Append(Quote(entry.File)).Append(",\n");
        text.Append("      \"sha256\": ").Append(Quote(entry.Sha256)).Append(",\n");
        text.Append("      \"sizeBytes\": ").Append(entry.SizeBytes.ToString(CultureInfo.InvariantCulture));
        if (entry.CollectionFamilies.Count > 0)
        {
            text.Append(",\n      \"collectionFamilies\": ").Append(Array(entry.CollectionFamilies));
        }

        text.Append("\n    }");
    }

    private static string Array(IEnumerable<string> values)
    {
        List<string> quoted = [.. values.Select(Quote)];
        return quoted.Count == 0 ? "[]" : "[" + string.Join(", ", quoted) + "]";
    }

    /// <summary>
    /// A JSON string. Only the two escapes JSON always requires plus the C0 range: a family name
    /// arrives from an OpenType <c>name</c> table and may hold anything, and <c>&lt;</c> or
    /// <c>&amp;</c> are not escaped because this file is never embedded in HTML and escaping them
    /// would make the committed bytes depend on which serializer wrote them.
    /// </summary>
    private static string Quote(string value)
    {
        var text = new StringBuilder(value.Length + 2);
        text.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    text.Append("\\\"");
                    break;
                case '\\':
                    text.Append("\\\\");
                    break;
                case '\n':
                    text.Append("\\n");
                    break;
                case '\r':
                    text.Append("\\r");
                    break;
                case '\t':
                    text.Append("\\t");
                    break;
                default:
                    if (c < ' ')
                    {
                        text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        text.Append(c);
                    }

                    break;
            }
        }

        text.Append('"');
        return text.ToString();
    }
}
