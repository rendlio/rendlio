namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §5 step 1: splits a format code into its sections. A <c>;</c> inside <c>"…"</c> or after
/// <c>\</c> does not split (§3).
/// </summary>
internal static class FormatCodeSections
{
    /// <summary>
    /// Splits the code. Total over any UTF-16 input: an unterminated quote or a dangling escape
    /// simply runs to the end of the code, and §5 step 6's validation is what rejects it.
    /// </summary>
    /// <param name="code">The format code.</param>
    /// <returns>
    /// The sections in source order, escapes and quotes left in place for the tokenizer. Always at
    /// least one entry — the empty code is one empty section, and §3 reads the whole as <c>General</c>.
    /// </returns>
    internal static List<string> Split(string code)
    {
        var sections = new List<string>(NumberFormatLimits.SectionLimit);
        int start = 0;
        bool quoted = false;
        for (int index = 0; index < code.Length; index++)
        {
            char current = code[index];
            if (quoted)
            {
                // No token recognition inside a quoted run (§4), so a backslash is an ordinary
                // character there and only the closing quote matters.
                quoted = current != '"';
                continue;
            }

            switch (current)
            {
                case '"':
                    quoted = true;
                    break;

                case '\\':
                    // The escaped character is consumed here so a `\;` cannot split, and is left in
                    // the section text so the tokenizer sees the escape it has to honour.
                    index++;
                    break;

                case ';':
                    sections.Add(code[start..index]);
                    start = index + 1;
                    break;

                default:
                    break;
            }
        }

        sections.Add(code[start..]);
        return sections;
    }
}
