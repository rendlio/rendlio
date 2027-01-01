using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Report;

/// <summary>
/// One warning code and its message template (FS-09 §6). Templates use
/// <see cref="string.Format(IFormatProvider, string, object?[])"/> placeholders and live
/// beside the code table in the owning FS module.
/// </summary>
/// <param name="Code">Warning code, <c>W</c> plus four digits.</param>
/// <param name="Template">Message template, e.g. <c>Default font '{0}' is not available; substituted '{1}'.</c></param>
public sealed record WarningMessageDefinition(string Code, string Template);

/// <summary>
/// Immutable code → template lookup. FS-09 §6 requires warning wording to come from a table
/// rather than from call sites, so the same code always reads the same way and the whole set
/// can be translated later. Each FS module contributes its own range (FS-00 §8) and the
/// engine composes them with <see cref="Combine"/>.
/// </summary>
public sealed partial class WarningMessageTable
{
    private readonly FrozenDictionary<string, string> _templates;

    private WarningMessageTable(FrozenDictionary<string, string> templates)
    {
        _templates = templates;
    }

    /// <summary>A table with no codes. Any <see cref="Format"/> call against it throws.</summary>
    public static WarningMessageTable Empty { get; } =
        new(FrozenDictionary<string, string>.Empty);

    /// <summary>The warning-code shape shared by every FS module (FS-09 §2).</summary>
    [GeneratedRegex(@"^W[0-9]{4}$", RegexOptions.CultureInvariant)]
    public static partial Regex CodePattern();

    /// <summary>Builds a table from one module's definitions.</summary>
    /// <param name="definitions">The module's code/template pairs.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definitions"/> is null.</exception>
    /// <exception cref="ArgumentException">A code is malformed, or appears twice.</exception>
    public static WarningMessageTable Create(IEnumerable<WarningMessageDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var templates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (WarningMessageDefinition definition in definitions)
        {
            ArgumentNullException.ThrowIfNull(definition);
            if (!CodePattern().IsMatch(definition.Code))
            {
                throw new ArgumentException(
                    $"Warning code '{definition.Code}' is not W plus four digits (FS-00 §8).",
                    nameof(definitions));
            }

            if (!templates.TryAdd(definition.Code, definition.Template))
            {
                throw new ArgumentException(
                    $"Warning code '{definition.Code}' is defined twice.",
                    nameof(definitions));
            }
        }

        return new WarningMessageTable(templates.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>
    /// Merges another module's table into this one. Two modules claiming the same code is a
    /// specification bug (FS-00 §8 partitions the ranges), so it throws rather than picking.
    /// </summary>
    /// <param name="other">The table to merge in.</param>
    /// <returns>The merged table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    /// <exception cref="ArgumentException">Both tables define the same code.</exception>
    public WarningMessageTable Combine(WarningMessageTable other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Create(
            _templates.Select(static p => new WarningMessageDefinition(p.Key, p.Value))
                .Concat(other._templates.Select(static p => new WarningMessageDefinition(p.Key, p.Value))));
    }

    /// <summary>
    /// Every code of this table with its template, in the order of the codes. The public list of warning
    /// codes is made from it, so it names each code there is and no other.
    /// </summary>
    public IReadOnlyList<WarningMessageDefinition> Definitions =>
    [
        .. _templates
            .Select(static pair => new WarningMessageDefinition(pair.Key, pair.Value))
            .OrderBy(static definition => definition.Code, StringComparer.Ordinal),
    ];

    /// <summary>True when the code has a template.</summary>
    /// <param name="code">The warning code.</param>
    /// <returns>Whether the code is known.</returns>
    public bool Contains(string code) => _templates.ContainsKey(code);

    /// <summary>
    /// Formats a warning message. Invariant culture always: a warning that reads differently
    /// on a German host would break golden fixtures and support triage alike.
    /// </summary>
    /// <param name="code">The warning code.</param>
    /// <param name="messageArgs">Template arguments, in template order.</param>
    /// <returns>The formatted message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="messageArgs"/> is null.</exception>
    /// <exception cref="ArgumentException">The code has no template in this table.</exception>
    /// <exception cref="FormatException">
    /// The template and the arguments disagree — an unescaped brace, or a placeholder with no
    /// corresponding argument. Every template goes through
    /// <see cref="string.Format(IFormatProvider, string, object?[])"/>, including the
    /// no-argument case, so brace escaping means the same thing whether arguments were
    /// supplied or not.
    /// </exception>
    public string Format(string code, IReadOnlyList<object?> messageArgs)
    {
        ArgumentNullException.ThrowIfNull(messageArgs);
        if (!_templates.TryGetValue(code, out string? template))
        {
            throw new ArgumentException(
                $"Warning code '{code}' has no message template. Add it to the owning FS module's code table.",
                nameof(code));
        }

        return string.Format(CultureInfo.InvariantCulture, template, [.. messageArgs]);
    }
}
