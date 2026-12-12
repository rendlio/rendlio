using System.Globalization;
using System.Text;

namespace Rendlio.Tools.GenCultures;

/// <summary>
/// Renders <c>src/Rendlio.NumberFormats/CultureData.g.cs</c>: UTF-8 without BOM, LF endings,
/// trailing newline, 4-space indents, cultures in FS-02 §15.4's order. Deliberately the same
/// shape as <c>tools/gen-features</c>' output — an <c>&lt;auto-generated&gt;</c> header, plain
/// literals, no runtime parsing of any kind.
/// </summary>
/// <remarks>
/// <para><b>Member order is load-bearing.</b> C# runs static field initializers in textual order,
/// so the per-culture fields are emitted before the collections that reference them. Reordering
/// them would leave <c>All</c> and the two dictionaries holding nulls, silently, at run time.</para>
/// <para>Only the header varies between machines (the provenance stamp). The data body is a pure
/// function of the rows handed in, so two runs against the same ICU database produce identical
/// bytes below the header.</para>
/// </remarks>
internal static class CultureDataFileGenerator
{
    /// <summary>Where the generated file lives, repo-relative with forward slashes.</summary>
    internal const string RelativePath = "src/Rendlio.NumberFormats/CultureData.g.cs";

    private const string Indent = "    ";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Renders the whole file.</summary>
    /// <param name="rows">The snapshotted cultures, in FS-02 §15.4's order.</param>
    /// <param name="provenance">The database the rows were read from.</param>
    /// <returns>The file content.</returns>
    /// <exception cref="InvalidOperationException">Two cultures mangle to the same identifier.</exception>
    internal static string Render(IReadOnlyList<CultureRow> rows, Provenance provenance)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(provenance);

        var identifiers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (CultureRow row in rows)
        {
            string identifier = Identifier(row.Bcp47);
            if (identifiers.TryGetValue(identifier, out string? taken))
            {
                throw new InvalidOperationException(
                    $"Cultures '{taken}' and '{row.Bcp47}' both mangle to the identifier "
                    + $"'{identifier}'. Rename one in the generator, or the file will not compile.");
            }

            identifiers.Add(identifier, row.Bcp47);
        }

        var text = new StringBuilder(96 * 1024);
        AppendHeader(text, provenance);
        AppendClassOpening(text);

        foreach (CultureRow row in rows)
        {
            AppendCulture(text, row);
        }

        AppendCollections(text, rows);
        AppendLookups(text);
        text.Append("}\n");
        return text.ToString();
    }

    /// <summary>
    /// The C# identifier a BCP-47 tag maps to: each hyphen-separated part Pascal-cased, e.g.
    /// <c>en-US</c> to <c>EnUs</c> and <c>zh-TW</c> to <c>ZhTw</c>.
    /// </summary>
    /// <param name="bcp47">The tag.</param>
    /// <returns>The identifier.</returns>
    /// <remarks>
    /// Invariant casing, always. Under <c>tr-TR</c> a culture-sensitive <c>ToUpper('i')</c> is
    /// <c>İ</c>, which would emit an identifier that does not compile — the same Turkish-I hazard
    /// <c>tools/gen-features</c> guards, and this tool runs with globalization switched ON.
    /// </remarks>
    internal static string Identifier(string bcp47)
    {
        ArgumentNullException.ThrowIfNull(bcp47);

        var text = new StringBuilder(bcp47.Length);
        foreach (string part in bcp47.Split('-'))
        {
            if (part.Length == 0)
            {
                continue;
            }

            text.Append(char.ToUpperInvariant(part[0])).Append(part[1..].ToLowerInvariant());
        }

        return text.ToString();
    }

    /// <summary>
    /// A C# string literal for a snapshotted value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The literal, quotes included.</returns>
    /// <remarks>
    /// Non-ASCII <em>whitespace</em>, control, format and surrogate characters are written as
    /// <c>\uXXXX</c>; everything else passes through verbatim. The split is chosen for the
    /// reviewer: five of the 26 group separators are U+00A0 and two are U+202F, and an invisible
    /// character that renders as a plain space is one a diff cannot be read against — while
    /// escaping the Cyrillic, CJK and Arabic month names too would make the file unreviewable.
    /// </remarks>
    internal static string Literal(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        StringBuilder text = new StringBuilder(value.Length + 2).Append('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '"':
                    text.Append("\\\"");
                    break;
                case '\\':
                    text.Append("\\\\");
                    break;
                case ' ':
                    text.Append(' ');
                    break;
                default:
                    text.Append(NeedsEscape(character)
                        ? "\\u" + ((int)character).ToString("x4", CultureInfo.InvariantCulture)
                        : character.ToString());
                    break;
            }
        }

        return text.Append('"').ToString();
    }

    /// <summary>
    /// Write-if-changed, newline-normalised so a CRLF working copy does not thrash.
    /// </summary>
    /// <param name="absolutePath">Where to write.</param>
    /// <param name="content">The rendered file.</param>
    /// <returns>Whether the file was written.</returns>
    internal static bool WriteIfChanged(string absolutePath, string content)
    {
        if (IsUnchanged(absolutePath, content))
        {
            return false;
        }

        string? directory = Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(absolutePath, Utf8NoBom.GetBytes(content));
        return true;
    }

    private static bool IsUnchanged(string absolutePath, string content) =>
        File.Exists(absolutePath)
        && string.Equals(
            Normalize(Utf8NoBom.GetString(File.ReadAllBytes(absolutePath))),
            Normalize(content),
            StringComparison.Ordinal);

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static bool NeedsEscape(char character) =>
        character is < ' ' or '\u007f'
        || char.IsWhiteSpace(character)
        || char.IsControl(character)
        || CharUnicodeInfo.GetUnicodeCategory(character)
            is UnicodeCategory.Format or UnicodeCategory.Surrogate;

    private static void AppendHeader(StringBuilder text, Provenance provenance)
    {
        text.Append("// <auto-generated>\n");
        text.Append("//   Generated by tools/gen-cultures from the .NET runtime's culture database.\n");
        text.Append("//   Do not edit by hand. Regenerate: dotnet run --project tools/gen-cultures\n");
        text.Append("//\n");
        text.Append("//   FS-02 §1: \"the engine never reads OS/ICU culture data at run time\". Below are the\n");
        text.Append("//   ten CultureSpec fields for the 26 LCIDs of FS-02 §15.4, frozen at generation time so\n");
        text.Append("//   that determinism (FS-00 §3 R4) does not depend on the host's ICU version.\n");
        text.Append("//\n");
        text.Append("//   THIS COMMITTED FILE IS THE SOURCE OF TRUTH — not the machine that produced it, and\n");
        text.Append("//   not the ICU database of any machine that later builds it. Regeneration is a manual\n");
        text.Append("//   maintenance step and CI must never regenerate-and-diff: ICU data varies by OS and by\n");
        text.Append("//   ICU version, so such a gate would go red on an unrelated OS update while quietly\n");
        text.Append("//   making rendered output a function of the build runner. The procedure, and what to\n");
        text.Append("//   check when the diff moves, are in the unpublished culture-snapshot note.\n");
        text.Append("//\n");
        text.Append("//   Month and day names are snapshotted with the Gregorian calendar FORCED. FS-02 §10.1\n");
        text.Append("//   decomposes serials as proleptic Gregorian, so a culture whose default calendar is not\n");
        text.Append("//   Gregorian — ar-SA, UmAlQura — must not contribute its own calendar's month names.\n");
        text.Append("//   Digit shaping is not snapshotted: §15.4 keeps ar-SA numerals Latin in M1.\n");
        text.Append("//\n");
        text.Append("//   Non-ASCII whitespace, control, format and surrogate characters are written as \\uXXXX\n");
        text.Append("//   escapes, so an invisible group separator (U+00A0, U+202F) is visible in review and\n");
        text.Append("//   cannot be mistaken for a plain space. Every other character is verbatim.\n");
        text.Append("//\n");
        text.Append("//   Snapshot provenance — the culture database these values came from:\n");
        text.Append("//     .NET runtime : ").Append(provenance.Framework).Append('\n');
        text.Append("//     Host OS      : ").Append(provenance.OperatingSystem).Append('\n');
        text.Append("//     ICU          : ").Append(provenance.Icu).Append('\n');
        text.Append("// </auto-generated>\n");
        text.Append('\n');
    }

    private static void AppendClassOpening(StringBuilder text)
    {
        text.Append("#nullable enable\n");
        text.Append('\n');
        text.Append("using System;\n");
        text.Append("using System.Collections.Frozen;\n");
        text.Append("using System.Collections.Generic;\n");
        text.Append('\n');
        text.Append("namespace Rendlio.NumberFormats;\n");
        text.Append('\n');
        text.Append("/// <summary>\n");
        text.Append("/// FS-02 §15.4's 26-culture snapshot: the table a <c>[$…-LCID]</c> modifier selects a\n");
        text.Append("/// section culture from (§15), and the engine's own default culture (§1).\n");
        text.Append("/// </summary>\n");
        text.Append("/// <remarks>\n");
        text.Append("/// <para>Lookup is exact. An LCID outside the 26 — the high-bit forms of §15 rule 1 and the\n");
        text.Append("/// <c>F800</c>/<c>F400</c> system formats of rule 2 included — returns\n");
        text.Append("/// <see langword=\"false\"/>, and the caller takes §15 rule 3: the engine culture, with a\n");
        text.Append("/// W2104 warning. A BCP-47 tag is matched ordinally, exactly as §15.4 spells it: FS-02 pins\n");
        text.Append("/// no case-folding rule for culture tags, so <c>en-us</c> misses and is reported rather\n");
        text.Append("/// than silently accepted.</para>\n");
        text.Append("/// <para>Each instance is shared process-wide and its array members must not be mutated —\n");
        text.Append("/// see the remark on <see cref=\"CultureSpec.EnUs\"/>, which is this table's en-US row.</para>\n");
        text.Append("/// </remarks>\n");
        text.Append("internal static class CultureData\n");
        text.Append("{\n");
    }

    private static void AppendCulture(StringBuilder text, CultureRow row)
    {
        string identifier = Identifier(row.Bcp47);

        text.Append(Indent).Append("/// <summary>").Append(row.Bcp47)
            .Append(" — LCID <c>0x").Append(row.LocaleId.ToString("X4", CultureInfo.InvariantCulture))
            .Append("</c>.</summary>\n");
        text.Append(Indent).Append("private static readonly CultureSpec ").Append(identifier).Append(" = new(\n");
        text.Append(Indent).Append(Indent).Append("Bcp47: ").Append(Literal(row.Bcp47)).Append(",\n");
        text.Append(Indent).Append(Indent).Append("DecimalSep: ").Append(Literal(row.DecimalSep)).Append(",\n");
        text.Append(Indent).Append(Indent).Append("GroupSep: ").Append(Literal(row.GroupSep)).Append(",\n");
        text.Append(Indent).Append(Indent).Append("GroupSizes: [")
            .AppendJoin(", ", row.GroupSizes.Select(size => size.ToString(CultureInfo.InvariantCulture)))
            .Append("],\n");
        AppendNames(text, "MonthNames", row.MonthNames, perLine: 6);
        AppendNames(text, "MonthAbbr", row.MonthAbbr, perLine: 6);
        AppendNames(text, "DayNames", row.DayNames, perLine: 4);
        AppendNames(text, "DayAbbr", row.DayAbbr, perLine: 4);
        text.Append(Indent).Append(Indent).Append("AmDesignator: ").Append(Literal(row.AmDesignator)).Append(",\n");
        text.Append(Indent).Append(Indent).Append("PmDesignator: ").Append(Literal(row.PmDesignator)).Append(");\n");
        text.Append('\n');
    }

    private static void AppendNames(StringBuilder text, string member, IReadOnlyList<string> names, int perLine)
    {
        text.Append(Indent).Append(Indent).Append(member).Append(":\n");
        text.Append(Indent).Append(Indent).Append("[\n");
        for (int index = 0; index < names.Count; index += perLine)
        {
            text.Append(Indent).Append(Indent).Append(Indent)
                .AppendJoin(", ", names.Skip(index).Take(perLine).Select(Literal))
                .Append(",\n");
        }

        text.Append(Indent).Append(Indent).Append("],\n");
    }

    private static void AppendCollections(StringBuilder text, IReadOnlyList<CultureRow> rows)
    {
        text.Append(Indent).Append("/// <summary>Every snapshotted culture, in FS-02 §15.4's order.</summary>\n");
        text.Append(Indent).Append("internal static readonly IReadOnlyList<CultureSpec> All =\n");
        text.Append(Indent).Append("[\n");
        foreach (CultureRow row in rows)
        {
            text.Append(Indent).Append(Indent).Append(Identifier(row.Bcp47)).Append(",\n");
        }

        text.Append(Indent).Append("];\n");
        text.Append('\n');

        text.Append(Indent).Append(
            "private static readonly FrozenDictionary<int, CultureSpec> ByLocaleId = new KeyValuePair<int, CultureSpec>[]\n");
        text.Append(Indent).Append("{\n");
        foreach (CultureRow row in rows)
        {
            text.Append(Indent).Append(Indent).Append("new(0x")
                .Append(row.LocaleId.ToString("X4", CultureInfo.InvariantCulture))
                .Append(", ").Append(Identifier(row.Bcp47)).Append("),\n");
        }

        text.Append(Indent).Append("}.ToFrozenDictionary();\n");
        text.Append('\n');

        text.Append(Indent).Append(
            "private static readonly FrozenDictionary<string, CultureSpec> ByTag = new KeyValuePair<string, CultureSpec>[]\n");
        text.Append(Indent).Append("{\n");
        foreach (CultureRow row in rows)
        {
            text.Append(Indent).Append(Indent).Append("new(").Append(Literal(row.Bcp47))
                .Append(", ").Append(Identifier(row.Bcp47)).Append("),\n");
        }

        text.Append(Indent).Append("}.ToFrozenDictionary(StringComparer.Ordinal);\n");
        text.Append('\n');
    }

    private static void AppendLookups(StringBuilder text)
    {
        text.Append(Indent).Append(
            "/// <summary>The engine default (FS-02 §1, §15 rule 4): en-US, LCID <c>0x0409</c>.</summary>\n");
        text.Append(Indent).Append("internal static CultureSpec EngineDefault => EnUs;\n");
        text.Append('\n');
        text.Append(Indent).Append("/// <summary>Looks an LCID up in the snapshot.</summary>\n");
        text.Append(Indent).Append(
            "/// <param name=\"localeId\">The LCID as written in the modifier, high bits included.</param>\n");
        text.Append(Indent).Append(
            "/// <param name=\"culture\">The section culture; the engine default on a miss, so a caller\n");
        text.Append(Indent).Append(
            "/// that reports §15 rule 3 has the culture it must fall back to already in hand.</param>\n");
        text.Append(Indent).Append("/// <returns>Whether the snapshot covers the LCID.</returns>\n");
        text.Append(Indent).Append("internal static bool TryGet(int localeId, out CultureSpec culture)\n");
        text.Append(Indent).Append("{\n");
        text.Append(Indent).Append(Indent).Append(
            "if (ByLocaleId.TryGetValue(localeId, out CultureSpec? found))\n");
        text.Append(Indent).Append(Indent).Append("{\n");
        text.Append(Indent).Append(Indent).Append(Indent).Append("culture = found;\n");
        text.Append(Indent).Append(Indent).Append(Indent).Append("return true;\n");
        text.Append(Indent).Append(Indent).Append("}\n");
        text.Append('\n');
        text.Append(Indent).Append(Indent).Append("culture = EngineDefault;\n");
        text.Append(Indent).Append(Indent).Append("return false;\n");
        text.Append(Indent).Append("}\n");
        text.Append('\n');
        text.Append(Indent).Append("/// <summary>Looks a BCP-47 tag up in the snapshot, ordinally.</summary>\n");
        text.Append(Indent).Append(
            "/// <param name=\"bcp47\">The tag, spelled as FS-02 §15.4 spells it.</param>\n");
        text.Append(Indent).Append(
            "/// <param name=\"culture\">The culture; the engine default on a miss.</param>\n");
        text.Append(Indent).Append("/// <returns>Whether the snapshot covers the tag.</returns>\n");
        text.Append(Indent).Append(
            "/// <exception cref=\"ArgumentNullException\"><paramref name=\"bcp47\"/> is null.</exception>\n");
        text.Append(Indent).Append("internal static bool TryGet(string bcp47, out CultureSpec culture)\n");
        text.Append(Indent).Append("{\n");
        text.Append(Indent).Append(Indent).Append("ArgumentNullException.ThrowIfNull(bcp47);\n");
        text.Append('\n');
        text.Append(Indent).Append(Indent).Append("if (ByTag.TryGetValue(bcp47, out CultureSpec? found))\n");
        text.Append(Indent).Append(Indent).Append("{\n");
        text.Append(Indent).Append(Indent).Append(Indent).Append("culture = found;\n");
        text.Append(Indent).Append(Indent).Append(Indent).Append("return true;\n");
        text.Append(Indent).Append(Indent).Append("}\n");
        text.Append('\n');
        text.Append(Indent).Append(Indent).Append("culture = EngineDefault;\n");
        text.Append(Indent).Append(Indent).Append("return false;\n");
        text.Append(Indent).Append("}\n");
    }
}
