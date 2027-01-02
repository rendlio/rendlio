using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Cli;

/// <summary>
/// <c>schemas/regional-profile.v1.schema.json</c> as a rule set, applied to every profile document
/// <see cref="RegionalProfiles.TryParse"/> reads into a
/// <see cref="Rendlio.NumberFormats.RegionalProfile"/>.
/// </summary>
/// <remarks>
/// <para><b>Why the document is enforced rather than described.</b> FS-10 §2 makes "an unreadable or
/// malformed file" exit 3 "never a silent fall back to the pin (FS-00 §3 R2)", and a profile file is
/// the one route into a <see cref="Rendlio.NumberFormats.RegionalProfile"/> a user writes by hand. A
/// rule the schema states and nothing checks is worse than an absent rule, because three documents —
/// FS-10 §2's row, <c>docs/public/regional-profiles.md</c> ("the full contract") and
/// <see cref="RegionalProfiles"/>'s own remarks — each tell that user the file is held to it. An empty <c>shortDate</c> composes
/// built-in id 14 to the empty code, which prints a date as the number it is (FS-02 §3), under a <b>W2113</b>
/// that says a machine stated it: the failure the sentences above are written against.</para>
/// <para><b>The schema is read, never restated.</b> The shipped document is embedded in this
/// assembly and parsed into the rules below, so a rule added there is enforced here without an edit,
/// and a rule taken out stops being enforced in the same commit that removes it. The alternative —
/// the same rules typed out in C# — is a second copy that drifts, and the drift is invisible
/// precisely because both halves look right on their own.</para>
/// <para><b>One rule is read in a dialect as well as read: <c>pattern</c>.</b> The document declares
/// <c>"$schema": ".../draft/2020-12/schema"</c>, whose <c>pattern</c> keyword is defined against
/// <b>ECMA-262</b> (§6.3.3), and .NET's engine is a different dialect — its <c>$</c> matches at the
/// end of the input <em>or immediately before a trailing line feed</em>, so the shipped
/// <c>name</c> rule handed to it as written admits a name ending in one, and FS-10 §7.1's canonical
/// id then carries a line break through the report. <see cref="EcmaPattern"/> translates the rule
/// into a .NET pattern of the same meaning and refuses, as a broken build, any construct whose two
/// readings differ; so the paragraph above holds for this keyword too, and what is enforced is
/// ECMA-262's reading of the schema's own text rather than .NET's reading of it.</para>
/// <para><b>A keyword this validator does not implement is a broken build, not an unchecked
/// rule.</b> <see cref="Parse"/> walks the schema's own keywords and throws for any it cannot
/// enforce, so widening the schema's vocabulary cannot quietly widen what a profile file may
/// contain. That is the same treatment <see cref="RegionalProfiles"/> gives a shipped preset that
/// will not parse, and for the same reason: both are this repository's own files, so neither is a
/// user error.</para>
/// <para><b>It is not a JSON-Schema implementation</b>, and nothing here should grow into one. The
/// vocabulary is what the shipped document uses — <c>type</c>, <c>required</c>,
/// <c>additionalProperties: false</c>, the two length rules, one <c>pattern</c> and the integer
/// bounds — and the paragraph above is what keeps that honest without a package whose licence,
/// footprint and behaviour would then have to be argued for in an ADR.</para>
/// </remarks>
internal sealed class RegionalProfileSchema
{
    /// <summary>Where the schema is committed — named in every message it produces.</summary>
    internal const string SourcePath = "schemas/regional-profile.v1.schema.json";

    /// <summary>The embedded schema's resource name, stated in the project file.</summary>
    internal const string ResourceName = "Rendlio.Cli.regional-profile.v1.schema.json";

    /// <summary>The longest value a message quotes back, in characters.</summary>
    /// <remarks>
    /// A field carrying a <c>pattern</c> and no <c>maxLength</c> could otherwise put a document's
    /// whole contents on a terminal. Every string rule but the pattern reports a length rather than
    /// a value, so this bounds the one message that quotes. <b>No field of the shipped schema
    /// reaches the truncation</b>: <c>name</c> is its only patterned field, its <c>maxLength</c> is
    /// this same number, and the length rules are checked first — so the bound is here for the
    /// schema this validator may be handed rather than for the one it ships with, which is the
    /// distinction the whole type is built on.
    /// </remarks>
    private const int LongestQuoted = 64;

    private readonly IReadOnlyList<string> _required;
    private readonly IReadOnlyList<Field> _fields;

    private RegionalProfileSchema(IReadOnlyList<string> required, IReadOnlyList<Field> fields)
    {
        _required = required;
        _fields = fields;
    }

    /// <summary>The schema this assembly ships, parsed once.</summary>
    internal static RegionalProfileSchema Shipped => Embedded.Value;

    /// <summary>The fields the schema declares, in its own order.</summary>
    internal IReadOnlyList<Field> Fields => _fields;

    /// <summary>The field names the schema's <c>required</c> array lists, in its own order.</summary>
    internal IReadOnlyList<string> Required => _required;

    /// <summary>
    /// Parses a schema document into the rules below.
    /// </summary>
    /// <param name="utf8">The schema document's bytes.</param>
    /// <returns>The parsed rule set.</returns>
    /// <exception cref="InvalidOperationException">
    /// The document is not a schema this validator can enforce in full — it will not parse, it is
    /// shaped differently, or it states a keyword or a type nothing below implements.
    /// </exception>
    /// <remarks>
    /// Takes the bytes rather than reading the resource itself so the gate above can be exercised:
    /// a test can hand it a document carrying an unimplemented keyword and read the refusal, which
    /// is the only way to know the gate is a gate and not a comment.
    /// </remarks>
    internal static RegionalProfileSchema Parse(ReadOnlySpan<byte> utf8)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8.ToArray());
        }
        catch (JsonException broken)
        {
            throw Unenforceable($"it is not valid JSON: {broken.Message}", broken);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Unenforceable("it is not a JSON object");
            }

            Keywords(root, RootKeywords, "the schema");

            if (!Declares(root, "type", JsonValueKind.String, out JsonElement type)
                || !string.Equals(type.GetString(), "object", StringComparison.Ordinal))
            {
                throw Unenforceable("its root is not declared \"type\": \"object\"");
            }

            if (!root.TryGetProperty("additionalProperties", out JsonElement closed)
                || closed.ValueKind != JsonValueKind.False)
            {
                // An open schema would need a rule this validator does not have: what to do with a
                // field it has never heard of. The refusal below is written against the closed one.
                throw Unenforceable("it does not state \"additionalProperties\": false");
            }

            if (!Declares(root, "required", JsonValueKind.Array, out JsonElement required)
                || !Declares(root, "properties", JsonValueKind.Object, out JsonElement properties))
            {
                throw Unenforceable("it has no \"required\" array and \"properties\" object");
            }

            List<Field> fields = [.. properties.EnumerateObject().Select(Rules)];
            List<string> names = [.. required.EnumerateArray().Select(static entry => entry.GetString() ?? string.Empty)];

            foreach (string name in names)
            {
                // A closed schema that requires a field it does not declare cannot be satisfied by
                // any document: the field is mandatory and forbidden at once.
                if (!fields.Exists(field => string.Equals(field.Name, name, StringComparison.Ordinal)))
                {
                    throw Unenforceable($"it requires '{name}', which it does not declare");
                }
            }

            return new RegionalProfileSchema(names, fields);
        }
    }

    /// <summary>
    /// Holds a document to the schema.
    /// </summary>
    /// <param name="document">The parsed document — a JSON object.</param>
    /// <param name="origin">What to name in a message: a path, or a preset's resource.</param>
    /// <param name="why">Which rule the document breaks, on failure.</param>
    /// <returns>Whether the document satisfies every rule.</returns>
    /// <remarks>
    /// <para><b>One rule per refusal, in a stated order</b> — every required field's presence, then
    /// every field the schema does not declare, then each declared field's own rules in the schema's
    /// order. A document breaking several rules is refused for the first of them, so the message is
    /// a fact about the document rather than about this walk's order; and the order is fixed so the
    /// same document always earns the same message.</para>
    /// <para>The caller may read a validated document's fields directly: presence is
    /// <c>required</c>, kind is <c>type</c>, and an integer's range has already been checked, so a
    /// <c>GetProperty(name).GetString()</c> after a <see langword="true"/> here cannot throw.</para>
    /// </remarks>
    internal bool TryValidate(JsonElement document, string origin, [NotNullWhen(false)] out string? why)
    {
        foreach (string name in _required)
        {
            if (!document.TryGetProperty(name, out _))
            {
                why = Refuse(origin, $"has no '{name}' field, and the schema requires it");
                return false;
            }
        }

        foreach (JsonProperty member in document.EnumerateObject())
        {
            if (!_fields.Any(field => string.Equals(field.Name, member.Name, StringComparison.Ordinal)))
            {
                why = Refuse(
                    origin,
                    $"carries a field the schema does not declare, '{member.Name}' — the schema is "
                        + "closed, so a field it has no row for is one nothing reads");
                return false;
            }
        }

        foreach (Field field in _fields)
        {
            if (document.TryGetProperty(field.Name, out JsonElement value)
                && Broken(field, value, origin) is string broken)
            {
                why = broken;
                return false;
            }
        }

        why = null;
        return true;
    }

    /// <summary>One field's rules, as the schema states them.</summary>
    /// <param name="Name">The field name — the document's own key.</param>
    /// <param name="IsText">Whether the declared type is <c>string</c> rather than <c>integer</c>.</param>
    /// <param name="MinLength">The <c>minLength</c> rule, when the schema states one.</param>
    /// <param name="MaxLength">The <c>maxLength</c> rule, when the schema states one.</param>
    /// <param name="Pattern">The compiled <c>pattern</c> rule, when the schema states one.</param>
    /// <param name="PatternText">That pattern as the schema spells it, for the message.</param>
    /// <param name="Minimum">The <c>minimum</c> rule, when the schema states one.</param>
    /// <param name="Maximum">The <c>maximum</c> rule, when the schema states one.</param>
    internal sealed record Field(
        string Name,
        bool IsText,
        int? MinLength,
        int? MaxLength,
        Regex? Pattern,
        string? PatternText,
        int? Minimum,
        int? Maximum);

    /// <summary>The keywords this validator implements at the schema's root.</summary>
    /// <remarks>
    /// <c>$schema</c>, <c>$id</c>, <c>title</c> and <c>description</c> state no rule about a
    /// document and are listed here because they are present, not because they are enforced.
    /// </remarks>
    private static readonly string[] RootKeywords =
    [
        "$schema", "$id", "title", "description", "type", "additionalProperties", "required", "properties",
    ];

    /// <summary>The keywords this validator implements on a field.</summary>
    private static readonly string[] FieldKeywords =
    [
        "type", "description", "minLength", "maxLength", "pattern", "minimum", "maximum",
    ];

    /// <summary>The rules a string field may carry, and therefore the ones an integer may not.</summary>
    private static readonly string[] TextKeywords = ["minLength", "maxLength", "pattern"];

    /// <summary>The rules an integer field may carry, and therefore the ones a string may not.</summary>
    private static readonly string[] NumberKeywords = ["minimum", "maximum"];

    private static Field Rules(JsonProperty property)
    {
        Keywords(property.Value, FieldKeywords, $"field '{property.Name}'");

        if (!Declares(property.Value, "type", JsonValueKind.String, out JsonElement declared))
        {
            throw Unenforceable($"field '{property.Name}' declares no type");
        }

        bool text = declared.GetString() switch
        {
            "string" => true,
            "integer" => false,
            _ => throw Unenforceable(
                $"field '{property.Name}' is declared \"{declared.GetString()}\", a type this "
                    + "validator does not implement"),
        };

        // A length rule on an integer, or a bound on a string, would be a rule nothing below reads —
        // the same silence the keyword gate exists to prevent, one level down.
        foreach (string keyword in text ? NumberKeywords : TextKeywords)
        {
            if (property.Value.TryGetProperty(keyword, out _))
            {
                throw Unenforceable(
                    $"field '{property.Name}' is declared \"{declared.GetString()}\" and carries "
                        + $"'{keyword}', which does not apply to that type");
            }
        }

        Regex? pattern = null;
        string? patternText = null;
        if (property.Value.TryGetProperty("pattern", out JsonElement stated))
        {
            patternText = stated.GetString();
            if (patternText is null)
            {
                throw Unenforceable($"field '{property.Name}' states a 'pattern' that is not a string");
            }

            // The schema's dialect is ECMA-262 and .NET's engine is not it, so what is compiled is
            // a translation of the rule rather than the rule's own text — see EcmaPattern for the
            // one difference the shipped document is exposed to.
            if (!EcmaPattern.TryTranslate(patternText, out string? translated, out string? foreign))
            {
                throw Unenforceable($"field '{property.Name}' states a 'pattern' {foreign}");
            }

            try
            {
                // NonBacktracking makes the linear-time guarantee structural: a 'pattern' stated
                // beside no 'maxLength' would otherwise hand an unbounded string from a user's file
                // to an unbounded backtracker, and the other cure — a wall-clock matchTimeout —
                // would make a refusal depend on how busy the machine is (FS-00 §3 R4).
                // CultureInvariant because a profile file is read the same way on every machine —
                // the host's culture may not reach a character class.
                pattern = new Regex(translated, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
            }
            catch (Exception malformed) when (malformed is ArgumentException or NotSupportedException)
            {
                // NotSupportedException is what the linear-time engine raises for a construct it
                // cannot run; EcmaPattern refuses every one of those first, so this is the second
                // net rather than the first.
                throw Unenforceable(
                    $"field '{property.Name}' states a 'pattern' .NET will not compile: {malformed.Message}",
                    malformed);
            }
        }

        return new Field(
            property.Name,
            text,
            Bound(property.Value, "minLength", property.Name),
            Bound(property.Value, "maxLength", property.Name),
            pattern,
            patternText,
            Bound(property.Value, "minimum", property.Name),
            Bound(property.Value, "maximum", property.Name));
    }

    private static int? Bound(JsonElement rule, string keyword, string field)
    {
        if (!rule.TryGetProperty(keyword, out JsonElement value))
        {
            return null;
        }

        if (!value.TryGetInt32(out int bound))
        {
            throw Unenforceable($"field '{field}' states a '{keyword}' that is not a 32-bit integer");
        }

        return bound;
    }

    private static void Keywords(JsonElement node, string[] implemented, string what)
    {
        foreach (JsonProperty member in node.EnumerateObject())
        {
            if (Array.IndexOf(implemented, member.Name) < 0)
            {
                throw Unenforceable(
                    $"{what} states '{member.Name}', a keyword this validator does not implement. "
                        + "Implement it in RegionalProfileSchema, or take it out of the schema — a "
                        + "rule the schema states and nothing enforces is the defect this type "
                        + "exists to make impossible");
            }
        }
    }

    private static bool Declares(JsonElement node, string keyword, JsonValueKind kind, out JsonElement value) =>
        node.TryGetProperty(keyword, out value) && value.ValueKind == kind;

    /// <summary>Which rule a value breaks, or <see langword="null"/> when it breaks none.</summary>
    private static string? Broken(Field field, JsonElement value, string origin)
    {
        if (field.IsText)
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                return Refuse(origin, $"field '{field.Name}' is {Kind(value)}, and the schema declares it a string");
            }

            string text = value.GetString()!;

            if (field.MinLength is int min && text.Length < min)
            {
                return Refuse(
                    origin,
                    $"field '{field.Name}' is {Measure(text)}, and the schema's minLength for it is "
                        + min.ToString(CultureInfo.InvariantCulture));
            }

            if (field.MaxLength is int max && text.Length > max)
            {
                return Refuse(
                    origin,
                    $"field '{field.Name}' is {Measure(text)}, and the schema's maxLength for it is "
                        + max.ToString(CultureInfo.InvariantCulture));
            }

            if (field.Pattern is not null && !field.Pattern.IsMatch(text))
            {
                return Refuse(
                    origin,
                    $"field '{field.Name}' is '{Quote(text)}', which the schema's pattern "
                        + $"{field.PatternText} rejects");
            }

            return null;
        }

        if (value.ValueKind != JsonValueKind.Number)
        {
            return Refuse(origin, $"field '{field.Name}' is {Kind(value)}, and the schema declares it an integer");
        }

        if (!value.TryGetInt32(out int number))
        {
            return Refuse(
                origin,
                $"field '{field.Name}' is {value.GetRawText()}, and the schema declares it an integer");
        }

        if (field.Minimum is int least && number < least)
        {
            return Refuse(
                origin,
                $"field '{field.Name}' is {number.ToString(CultureInfo.InvariantCulture)}, and the "
                    + $"schema's minimum for it is {least.ToString(CultureInfo.InvariantCulture)}");
        }

        if (field.Maximum is int most && number > most)
        {
            return Refuse(
                origin,
                $"field '{field.Name}' is {number.ToString(CultureInfo.InvariantCulture)}, and the "
                    + $"schema's maximum for it is {most.ToString(CultureInfo.InvariantCulture)}");
        }

        return null;
    }

    private static string Refuse(string origin, string what) => $"'{origin}' {what} ({SourcePath})";

    private static string Measure(string text) => text.Length == 0
        ? "empty"
        : $"{text.Length.ToString(CultureInfo.InvariantCulture)} characters";

    private static string Kind(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "a string",
        JsonValueKind.Number => "a number",
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Array => "an array",
        JsonValueKind.Object => "an object",
        JsonValueKind.Null => "null",
        _ => "absent",
    };

    /// <summary>A value as a message quotes it — bounded, and never split through a surrogate pair.</summary>
    private static string Quote(string text)
    {
        if (text.Length <= LongestQuoted)
        {
            return text;
        }

        int cut = char.IsHighSurrogate(text[LongestQuoted - 1]) ? LongestQuoted - 1 : LongestQuoted;
        return string.Concat(text.AsSpan(0, cut), "…");
    }

    private static InvalidOperationException Unenforceable(string why, Exception? cause = null) =>
        new($"Rendlio.Cli carries a regional-profile schema it cannot enforce: {why}. "
            + $"The document is '{SourcePath}', embedded by an EmbeddedResource item in the project "
            + "file as '" + ResourceName + "'.",
            cause);

    /// <summary>
    /// Holds the one parse of the embedded schema.
    /// </summary>
    /// <remarks>
    /// Nested for the reason <see cref="RegionalProfiles.Presets"/>'s does it: the read stays lazy,
    /// so a run that passes no <c>--regional-profile</c> never touches the resource, and nothing
    /// here depends on the order static initialisers run in.
    /// </remarks>
    private static class Embedded
    {
        internal static RegionalProfileSchema Value { get; } = Read();

        private static RegionalProfileSchema Read()
        {
            Assembly self = typeof(RegionalProfileSchema).Assembly;
            using Stream? stream = self.GetManifestResourceStream(ResourceName);

            if (stream is null)
            {
                throw Unenforceable("the resource is not in this assembly");
            }

            byte[] buffer = new byte[stream.Length];
            stream.ReadExactly(buffer);

            return Parse(buffer);
        }
    }
}
