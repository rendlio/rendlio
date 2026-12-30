using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Rendlio.Recalc;

/// <summary>
/// One certified function of one scope of the Supported Profile (FS-11 §6).
/// </summary>
/// <param name="Name">The function, in the canonical upper-case spelling ECMA-376 uses.</param>
/// <param name="ArgForms">The argument forms certified, as the profile states them.</param>
/// <param name="CertifiedBy">
/// The fixture row that certified it. §6 rule 1: "a scope entry with no fixture is visible as a
/// missing key rather than as an absent argument".
/// </param>
/// <param name="Notes">What the certification does and does not cover. Empty when there is nothing to add.</param>
public sealed record ProfileFunction(
    string Name,
    IReadOnlyList<string> ArgForms,
    string CertifiedBy,
    string Notes);

/// <summary>
/// <c>spec/recalc-profile-v1.yaml</c> (FS-11 §6): the published, versioned promise of what the
/// external engine evaluates, per scope — and the document FS-11 §2.7 (c) rows 1 and 2 refuse
/// against.
/// </summary>
/// <remarks>
/// <para><b>The published file is the one the engine reads.</b> It is embedded as a resource of
/// this assembly rather than read from disk, because FS-00 §3 R3 admits I/O in PARSE and EMIT only
/// and a preflight is neither. Embedding also removes path resolution from the contract: there is
/// no search order, no deployment in which the promise is missing or has been edited, and no way
/// for the published artefact and the enforced one to be two files.</para>
/// <para><b>It is the published promise, not the engine's capability.</b> FS-11 §4 makes
/// <see cref="IRecalcEngine.SupportedFunctions"/> the runtime source of truth and requires CI to
/// assert it is a <em>superset</em> of this document — the engine may support more, and Rendlio
/// still refuses anything outside the YAML. <see cref="FunctionsMissingFrom"/> is that
/// assertion.</para>
/// <para><b><c>formatting</c> is populated and <c>strict-v1</c> is not</b>, and the two
/// emptinesses were never the same one. Phase 3e (RE-1185) certified the formatting scope against
/// the values Excel saved and it now carries the functions that reproduced them, each with the
/// <c>REC/format-eval-certify-*</c> row that earned it; <c>strict-v1</c> waits on M4's oracle rig,
/// which is a different oracle (§6 rule 1) and not a later run of the same one. A function with no
/// passing row is outside the scope, and so is a call in a form <c>argForms</c> does not state:
/// every rule that makes one is refused by §2.7 (c) row 1, reported rather than approximated.</para>
/// </remarks>
public sealed class RecalcProfile
{
    /// <summary>FS-11 §2.7's scope, reached in the default mode whenever the engine is available.</summary>
    public const string FormattingScope = "formatting";

    /// <summary>FS-11 §3's scope, reached only under <c>--recalculate=strict-v1</c>.</summary>
    public const string StrictV1Scope = "strict-v1";

    /// <summary>The document's schema tag (FS-11 §6).</summary>
    public const string SchemaId = "rendlio-recalc-profile/v1";

    /// <summary>
    /// The clock-binding statement that replaced the excluded-by-design <c>clock</c> list
    /// (§6 rule 2): <c>NOW</c> and <c>TODAY</c> evaluate to the run's reference date.
    /// </summary>
    public const string ReferenceDateClockBinding = "reference-date";

    /// <summary>The path the profile is published and committed at, for error messages and tests.</summary>
    public const string SourcePath = "spec/recalc-profile-v1.yaml";

    /// <summary>
    /// The resource name, pinned by the <c>LogicalName</c> in this project's csproj. Stated rather
    /// than left to the SDK's default, which for a file outside the project cone is derived from
    /// the link path and would change silently under an unrelated directory move.
    /// </summary>
    public const string ResourceName = "Rendlio.Recalc.recalc-profile-v1.yaml";

    private static readonly string[] ScalarKeys =
        ["schema", "profileVersion", "engine", "engineVersion", "clockBinding"];

    private readonly Dictionary<string, IReadOnlyList<ProfileFunction>> _scopes;
    private readonly Dictionary<string, IReadOnlyList<string>> _excludedByDesign;
    private readonly HashSet<string> _excludedFunctions;
    private readonly Dictionary<(string Scope, string Function), ArgumentForm[]> _forms = [];

    /// <summary>Builds a profile from its parts — what a test double's engine returns.</summary>
    /// <param name="schema">The schema tag, normally <see cref="SchemaId"/>.</param>
    /// <param name="profileVersion">The profile version, <c>1.0</c> upwards.</param>
    /// <param name="engine">The engine the profile was certified against.</param>
    /// <param name="engineVersion">That engine's pinned semver.</param>
    /// <param name="clockBinding">What <c>NOW</c>/<c>TODAY</c> evaluate to.</param>
    /// <param name="scopes">The certified functions, per scope.</param>
    /// <param name="excludedByDesign">FS-11 §3.4's families, per category.</param>
    /// <param name="structuralExclusions">The constructs excluded in both scopes.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    public RecalcProfile(
        string schema,
        string profileVersion,
        string engine,
        string engineVersion,
        string clockBinding,
        IReadOnlyDictionary<string, IReadOnlyList<ProfileFunction>> scopes,
        IReadOnlyDictionary<string, IReadOnlyList<string>> excludedByDesign,
        IReadOnlyList<string> structuralExclusions)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(profileVersion);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(engineVersion);
        ArgumentNullException.ThrowIfNull(clockBinding);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(excludedByDesign);
        ArgumentNullException.ThrowIfNull(structuralExclusions);

        Schema = schema;
        ProfileVersion = profileVersion;
        Engine = engine;
        EngineVersion = engineVersion;
        ClockBinding = clockBinding;
        StructuralExclusions = [.. structuralExclusions];

        _scopes = new Dictionary<string, IReadOnlyList<ProfileFunction>>(StringComparer.Ordinal);
        foreach ((string name, IReadOnlyList<ProfileFunction> functions) in scopes)
        {
            _scopes[name] = [.. functions];
            foreach (ProfileFunction function in functions.Where(static f => f.ArgForms.Count > 0))
            {
                _forms[(name, function.Name.ToUpperInvariant())] =
                    [.. function.ArgForms.Select(ArgumentForm.Parse)];
            }
        }

        _excludedByDesign = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        _excludedFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string category, IReadOnlyList<string> functions) in excludedByDesign)
        {
            _excludedByDesign[category] = [.. functions];
            _excludedFunctions.UnionWith(functions);
        }

        Scopes = new ReadOnlyDictionary<string, IReadOnlyList<ProfileFunction>>(_scopes);
        ExcludedByDesign = new ReadOnlyDictionary<string, IReadOnlyList<string>>(_excludedByDesign);
    }

    /// <summary>The document's schema tag.</summary>
    public string Schema { get; }

    /// <summary>The profile version. Versions only ever add (§6 rule 3).</summary>
    public string ProfileVersion { get; }

    /// <summary>The engine the profile was certified against.</summary>
    public string Engine { get; }

    /// <summary>That engine's pinned semver — part of the build (FS-11 §2.7 (e)).</summary>
    public string EngineVersion { get; }

    /// <summary>What <c>NOW</c> and <c>TODAY</c> evaluate to (§6 rule 2).</summary>
    public string ClockBinding { get; }

    /// <summary>The certified functions, per scope.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ProfileFunction>> Scopes { get; }

    /// <summary>FS-11 §3.4's excluded-by-design families, per category. Applies to both scopes.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ExcludedByDesign { get; }

    /// <summary>The constructs excluded in both scopes (external references, arrays, cycles).</summary>
    public IReadOnlyList<string> StructuralExclusions { get; }

    /// <summary>The published profile — <c>spec/recalc-profile-v1.yaml</c>, parsed once.</summary>
    /// <remarks>
    /// Lazy: a conversion of a workbook with no expression formatting never touches it. The parse
    /// is held in a nested type so that a static field initialiser elsewhere on this class cannot
    /// order itself in front of it.
    /// </remarks>
    public static RecalcProfile Published => Bundled.Value;

    /// <summary>Reads and parses the embedded profile.</summary>
    /// <returns>The published profile.</returns>
    /// <exception cref="InvalidOperationException">
    /// The resource is not embedded in this assembly, or the document is not in FS-11 §6's shape.
    /// </exception>
    /// <remarks>
    /// Parses on every call. <see cref="Published"/> is the cached one and is what engine code
    /// reads; this exists so a test can parse the committed bytes twice and compare.
    /// </remarks>
    public static RecalcProfile Load() =>
        Parse(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(ReadResource()), SourcePath);

    /// <summary>Reads the embedded profile's bytes.</summary>
    /// <returns>A fresh array holding the whole resource.</returns>
    /// <exception cref="InvalidOperationException">The resource is not embedded in this assembly.</exception>
    public static byte[] ReadResource()
    {
        Assembly self = typeof(RecalcProfile).Assembly;

        using Stream stream = self.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Rendlio.Recalc is missing the embedded resource '{ResourceName}'. It is "
                + $"'{SourcePath}', pulled in by an EmbeddedResource item in the project file that "
                + "the build must have dropped.");

        // Manifest-resource streams are backed by the loaded image and always report their length,
        // so the whole thing can be sized once. ReadExactly rather than Read: a short read is a
        // corrupt assembly, not something to paper over with a loop that returns less.
        byte[] buffer = new byte[stream.Length];
        stream.ReadExactly(buffer);
        return buffer;
    }

    /// <summary>
    /// Parses a profile document in FS-11 §6's shape.
    /// </summary>
    /// <param name="document">The YAML text.</param>
    /// <param name="origin">Where it came from, for the refusal messages.</param>
    /// <returns>The parsed profile.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="InvalidOperationException">The document is not in §6's shape.</exception>
    /// <remarks>
    /// <para><b>A reader for §6's shape, and nothing wider.</b> It is not a YAML implementation and
    /// does not try to be: ADR-004 records that the one YAML library in this repository is scoped
    /// to <c>tools/gen-features</c> and that "a <c>PackageReference</c> to YamlDotNet from anywhere
    /// under <c>src/</c> fails review: the engine reads workbooks, never YAML". What §6 describes
    /// is a fixed set of keys, flow sequences of scalars and one block sequence of four-key
    /// mappings, so the grammar this accepts is exactly that.</para>
    /// <para><b>Everything outside it is refused loudly</b> — an unknown key, a tab, a duplicate
    /// key, an unclosed flow sequence, a missing required key. A profile the reader cannot hold is
    /// a published promise nobody can check, and guessing at one would be the silent approximation
    /// §6 rule 4 is written against.</para>
    /// </remarks>
    public static RecalcProfile Parse(string document, string origin)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(origin);

        List<Line> lines = Scan(document, origin);
        Dictionary<string, string> scalars = new(StringComparer.Ordinal);
        Dictionary<string, IReadOnlyList<ProfileFunction>> scopes = new(StringComparer.Ordinal);
        Dictionary<string, IReadOnlyList<string>> excluded = new(StringComparer.Ordinal);
        List<string>? structural = null;
        bool scopesStated = false;
        bool excludedStated = false;

        int index = 0;
        while (index < lines.Count)
        {
            Line line = lines[index];
            if (line.Indent != 0)
            {
                throw Malformed(origin, line, "a top-level key was expected at column 0");
            }

            (string key, string value) = SplitKey(origin, line);
            index++;

            if (Array.IndexOf(ScalarKeys, key) >= 0)
            {
                Add(origin, line, scalars, key, Scalar(origin, line, value));
            }
            else if (key == "scopes")
            {
                if (scopesStated)
                {
                    throw Malformed(origin, line, "'scopes' is stated twice");
                }

                scopesStated = true;
                RequireBlock(origin, line, value);
                int indent = OpenBlock(lines, index, line, origin);
                while (index < lines.Count && lines[index].Indent == indent)
                {
                    Line at = lines[index];
                    string name = SplitKey(origin, at).Key;
                    index++;
                    Add(origin, at, scopes, name, ReadFunctions(lines, ref index, at, origin));
                }
            }
            else if (key == "excludedByDesign")
            {
                if (excludedStated)
                {
                    throw Malformed(origin, line, "'excludedByDesign' is stated twice");
                }

                excludedStated = true;
                RequireBlock(origin, line, value);
                int indent = OpenBlock(lines, index, line, origin);
                while (index < lines.Count && lines[index].Indent == indent)
                {
                    Line at = lines[index];
                    (string category, string inline) = SplitKey(origin, at);
                    Add(origin, at, excluded, category, Sequence(origin, at, inline));
                    index++;
                }
            }
            else if (key == "structuralExclusions")
            {
                if (structural is not null)
                {
                    throw Malformed(origin, line, "'structuralExclusions' is stated twice");
                }

                structural = Sequence(origin, line, value);
            }
            else
            {
                throw Malformed(
                    origin,
                    line,
                    $"'{key}' is not one of FS-11 §6's keys. The document states schema, "
                        + "profileVersion, engine, engineVersion, clockBinding, scopes, "
                        + "excludedByDesign and structuralExclusions, and nothing else");
            }
        }

        foreach (string key in ScalarKeys)
        {
            if (!scalars.ContainsKey(key))
            {
                throw Missing(origin, key);
            }
        }

        if (scopes.Count == 0)
        {
            throw Missing(origin, "scopes");
        }

        return new RecalcProfile(
            scalars["schema"],
            scalars["profileVersion"],
            scalars["engine"],
            scalars["engineVersion"],
            scalars["clockBinding"],
            scopes,
            excluded,
            structural ?? throw Missing(origin, "structuralExclusions"));
    }

    /// <summary>The functions one scope publishes, by name.</summary>
    /// <param name="scope">The scope — <see cref="FormattingScope"/> or <see cref="StrictV1Scope"/>.</param>
    /// <returns>
    /// The names, compared case-insensitively. Empty for a scope this profile does not carry, which
    /// is the same answer as a scope carrying nothing: an unpublished scope promises nothing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is null.</exception>
    /// <remarks>
    /// <b>Case-insensitive, and that is a decision about this lookup rather than about Excel.</b>
    /// The profile is written in the canonical upper-case spelling ECMA-376 and Excel's own UI use;
    /// what <see cref="IRecalcEngine.PrepareExpression"/> returns is the shim's spelling. An
    /// ordinal comparison would turn a spelling difference into a false refusal — a rule reported
    /// as using a function outside the profile while the profile names it — and a false refusal is
    /// exactly the failure FS-11 §2.7 (c)'s "names the function or the cause" exists to avoid. The
    /// refusal still quotes the engine's spelling, so W2502 names what the file said.
    /// </remarks>
    public IReadOnlySet<string> FunctionsInScope(string scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        if (_scopes.TryGetValue(scope, out IReadOnlyList<ProfileFunction>? functions))
        {
            foreach (ProfileFunction function in functions)
            {
                names.Add(function.Name);
            }
        }

        return names;
    }

    /// <summary>
    /// What keeps one call out of every form <paramref name="scope"/> certifies for its function.
    /// </summary>
    /// <param name="scope">One of §6's scopes.</param>
    /// <param name="call">The call, as the engine reported it.</param>
    /// <returns>
    /// The end of "function X with …", or <see langword="null"/> when a form covers the call or
    /// the document states none — which is what an engine's own registry looks like.
    /// </returns>
    internal string? OutsideForms(string scope, FunctionCall call)
    {
        string? why = null;
        if (_forms.TryGetValue((scope, call.Function.ToUpperInvariant()), out ArgumentForm[]? forms))
        {
            foreach (ArgumentForm form in forms)
            {
                string? refused = form.Refuse(call.Arguments);
                if (refused is null)
                {
                    return null;
                }

                why ??= refused;
            }
        }

        return why;
    }

    /// <summary>
    /// Whether a function is on FS-11 §3.4's excluded-by-design list — outside every scope by
    /// definition, and never addable to profile v1.x.
    /// </summary>
    /// <param name="function">The function name, in any casing.</param>
    /// <returns><see langword="true"/> when it is excluded by design.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is null.</exception>
    /// <remarks>
    /// <c>NOW</c> and <c>TODAY</c> are deliberately not on the list: §6 rule 2 struck the
    /// <c>clock</c> category and <see cref="ClockBinding"/> states in its place what they evaluate
    /// to. A profile still carrying a <c>clock</c> category is stale, and this method would then
    /// refuse the clock row — which is the document's error to fix, not this method's to special-case.
    /// </remarks>
    public bool IsExcludedByDesign(string function)
    {
        ArgumentNullException.ThrowIfNull(function);
        return _excludedFunctions.Contains(function);
    }

    /// <summary>
    /// The functions this profile publishes in <paramref name="scope"/> that
    /// <paramref name="engineProfile"/> does not carry — FS-11 §4's superset rule, as an assertion.
    /// </summary>
    /// <param name="engineProfile">What <see cref="IRecalcEngine.SupportedFunctions"/> returned.</param>
    /// <param name="scope">The scope to compare.</param>
    /// <returns>
    /// The missing names, sorted ordinally so the failure reads the same on every host. Empty when
    /// the engine is a superset, which is what CI requires.
    /// </returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// The comparison is one-way on purpose: the engine supporting <em>more</em> than the published
    /// promise is the expected state and is not a finding. What would be a finding is the published
    /// promise naming a function the engine cannot evaluate, because that is a promise the build
    /// cannot keep.
    /// </remarks>
    public IReadOnlyList<string> FunctionsMissingFrom(RecalcProfile engineProfile, string scope)
    {
        ArgumentNullException.ThrowIfNull(engineProfile);
        ArgumentNullException.ThrowIfNull(scope);

        IReadOnlySet<string> supported = engineProfile.FunctionsInScope(scope);
        List<string> missing = [.. FunctionsInScope(scope).Where(name => !supported.Contains(name))];
        missing.Sort(StringComparer.Ordinal);
        return missing;
    }

    private static List<ProfileFunction> ReadFunctions(
        List<Line> lines,
        ref int index,
        Line scope,
        string origin)
    {
        (_, string inline) = SplitKey(origin, scope);
        if (inline.Length > 0)
        {
            List<string> empty = Sequence(origin, scope, inline);
            if (empty.Count > 0)
            {
                throw Malformed(
                    origin,
                    scope,
                    "a scope's functions are a block sequence of mappings (FS-11 §6), so only the "
                        + "empty flow sequence `[]` may be written inline");
            }

            return [];
        }

        List<ProfileFunction> functions = [];
        int entryIndent = scope.Indent + 2;
        while (index < lines.Count && lines[index].Indent == entryIndent && lines[index].Text.StartsWith("- ", StringComparison.Ordinal))
        {
            Line head = lines[index] with { Indent = entryIndent + 2, Text = lines[index].Text[2..] };
            index++;

            Dictionary<string, string> entry = new(StringComparer.Ordinal);
            (string firstKey, string firstValue) = SplitKey(origin, head);
            Add(origin, head, entry, firstKey, firstValue);

            while (index < lines.Count && lines[index].Indent == head.Indent)
            {
                Line at = lines[index];
                (string key, string value) = SplitKey(origin, at);
                Add(origin, at, entry, key, value);
                index++;
            }

            functions.Add(BuildFunction(origin, head, entry));
        }

        if (functions.Count == 0)
        {
            throw Malformed(
                origin,
                scope,
                "a scope with no functions is written `[]`, so that an empty promise is visible "
                    + "rather than implied by a missing block");
        }

        return functions;
    }

    private static ProfileFunction BuildFunction(string origin, Line at, Dictionary<string, string> entry)
    {
        foreach (string key in entry.Keys)
        {
            if (key is not ("name" or "argForms" or "certifiedBy" or "notes"))
            {
                throw Malformed(
                    origin,
                    at,
                    $"'{key}' is not one of FS-11 §6's function keys (name, argForms, certifiedBy, notes)");
            }
        }

        if (!entry.TryGetValue("name", out string? name))
        {
            throw Malformed(origin, at, "a scope entry states no 'name'");
        }

        if (!entry.TryGetValue("certifiedBy", out string? certifiedBy))
        {
            throw Malformed(
                origin,
                at,
                $"'{name}' states no 'certifiedBy'. FS-11 §6 rule 1: a function enters a scope only "
                    + "with at least one certification fixture");
        }

        List<string> argForms = entry.TryGetValue("argForms", out string? forms)
            ? Sequence(origin, at, forms)
            : [];

        return new ProfileFunction(
            Scalar(origin, at, name),
            argForms,
            Scalar(origin, at, certifiedBy),
            entry.TryGetValue("notes", out string? notes) ? Scalar(origin, at, notes) : string.Empty);
    }

    /// <summary>The indent a block mapping's keys sit at, having checked that it has any.</summary>
    private static int OpenBlock(List<Line> lines, int index, Line parent, string origin)
    {
        int indent = parent.Indent + 2;
        return index < lines.Count && lines[index].Indent == indent
            ? indent
            : throw Malformed(origin, parent, $"'{SplitKey(origin, parent).Key}' opens a block with no keys in it");
    }

    private static void Add<T>(string origin, Line at, Dictionary<string, T> into, string key, T value)
    {
        if (!into.TryAdd(key, value))
        {
            throw Malformed(origin, at, $"'{key}' is stated twice");
        }
    }

    private static (string Key, string Value) SplitKey(string origin, Line line)
    {
        int colon = IndexOfKeySeparator(line.Text);
        if (colon < 0)
        {
            throw Malformed(origin, line, "a 'key: value' pair was expected");
        }

        return (line.Text[..colon].Trim(), line.Text[(colon + 1)..].Trim());
    }

    /// <summary>
    /// The <c>:</c> that ends a key — the first one outside quotes that is followed by a space or
    /// ends the line, so a value like <c>rendlio-recalc-profile/v1</c> or a fixture row holding one
    /// is never split.
    /// </summary>
    private static int IndexOfKeySeparator(string text)
    {
        bool quoted = false;
        for (int at = 0; at < text.Length; at++)
        {
            if (text[at] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && text[at] == ':' && (at + 1 == text.Length || text[at + 1] == ' '))
            {
                return at;
            }
        }

        return -1;
    }

    private static void RequireBlock(string origin, Line line, string value)
    {
        if (value.Length > 0)
        {
            throw Malformed(origin, line, $"'{SplitKey(origin, line).Key}' opens a block, so nothing follows the colon");
        }
    }

    private static string Scalar(string origin, Line at, string value)
    {
        if (value.Length == 0)
        {
            return string.Empty;
        }

        if (value[0] != '"')
        {
            return value.Contains('"', StringComparison.Ordinal)
                ? throw Malformed(origin, at, $"'{value}' mixes a plain scalar with a quote")
                : value;
        }

        if (value.Length < 2 || value[^1] != '"')
        {
            throw Malformed(origin, at, $"'{value}' opens a quoted scalar and does not close it");
        }

        string inner = value[1..^1];
        return inner.Contains('"', StringComparison.Ordinal) || inner.Contains('\\', StringComparison.Ordinal)
            ? throw Malformed(
                origin,
                at,
                $"'{value}' carries a quote or a backslash inside a quoted scalar. FS-11 §6's "
                    + "document needs no escapes and this reader implements none, rather than "
                    + "implementing some of YAML's")
            : inner;
    }

    private static List<string> Sequence(string origin, Line at, string value)
    {
        if (value.Length < 2 || value[0] != '[' || value[^1] != ']')
        {
            throw Malformed(origin, at, $"'{value}' is not a flow sequence — FS-11 §6 writes these as `[a, b]`");
        }

        string inner = value[1..^1].Trim();
        if (inner.Length == 0)
        {
            return [];
        }

        List<string> items = [];
        bool quoted = false;
        int start = 0;
        for (int index = 0; index <= inner.Length; index++)
        {
            if (index < inner.Length && inner[index] == '"')
            {
                quoted = !quoted;
            }
            else if (index == inner.Length || (!quoted && inner[index] == ','))
            {
                items.Add(Scalar(origin, at, inner[start..index].Trim()));
                start = index + 1;
            }
        }

        if (quoted)
        {
            throw Malformed(origin, at, $"'{value}' leaves a quoted item open");
        }

        return items;
    }

    /// <summary>
    /// The document as logical lines: comments and blanks dropped, a flow sequence that wraps
    /// joined back into the line it belongs to.
    /// </summary>
    private static List<Line> Scan(string document, string origin)
    {
        List<Line> lines = [];
        string[] physical = document.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        for (int at = 0; at < physical.Length; at++)
        {
            string text = StripComment(physical[at]).TrimEnd();
            if (text.Trim().Length == 0)
            {
                continue;
            }

            int indent = 0;
            while (indent < text.Length && text[indent] == ' ')
            {
                indent++;
            }

            if (text[indent] == '\t' || text.AsSpan(0, indent).Contains('\t'))
            {
                throw Malformed(origin, new Line(at + 1, indent, text.Trim()), "YAML forbids a tab in indentation");
            }

            Line line = new(at + 1, indent, text[indent..]);

            // A flow sequence may wrap, which FS-11 §6's own document does for the pivot/cube row
            // and for structuralExclusions. Join it back up here rather than teaching every reader
            // below about continuations.
            while (Unbalanced(line.Text))
            {
                at++;
                if (at >= physical.Length)
                {
                    throw Malformed(origin, line, "a flow sequence is opened and never closed");
                }

                line = line with { Text = line.Text + " " + StripComment(physical[at]).Trim() };
            }

            lines.Add(line);
        }

        return lines;
    }

    private static bool Unbalanced(string text)
    {
        bool quoted = false;
        int depth = 0;
        foreach (char character in text)
        {
            if (character == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && character == '[')
            {
                depth++;
            }
            else if (!quoted && character == ']')
            {
                depth--;
            }
        }

        return depth > 0;
    }

    /// <summary>
    /// Everything before an unquoted <c>#</c> that starts a comment — one at the start of the line
    /// or preceded by whitespace, which is YAML's own rule and is what keeps a fixture row like
    /// <c>REC/format-eval-certify-math#row3</c> intact.
    /// </summary>
    private static string StripComment(string text)
    {
        bool quoted = false;
        for (int at = 0; at < text.Length; at++)
        {
            if (text[at] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && text[at] == '#' && (at == 0 || text[at - 1] is ' ' or '\t'))
            {
                return text[..at];
            }
        }

        return text;
    }

    private static InvalidOperationException Missing(string origin, string key) =>
        new($"'{origin}' states no '{key}'. FS-11 §6's document carries it.");

    private static InvalidOperationException Malformed(string origin, Line line, string detail) =>
        new(string.Create(
            CultureInfo.InvariantCulture,
            $"'{origin}' line {line.Number}: {detail}. The profile is FS-11 §6's document and is read by a reader for that shape alone."));

    /// <summary>One logical line: its 1-based number, its indent, and its content with the indent removed.</summary>
    private readonly record struct Line(int Number, int Indent, string Text);

    /// <summary>
    /// Holds the one parse of the published profile. A nested type rather than a static field on
    /// <see cref="RecalcProfile"/> itself: static field initialisers run in declaration order, so a
    /// field added above this one could otherwise observe it unset.
    /// </summary>
    private static class Bundled
    {
        internal static RecalcProfile Value { get; } = Load();
    }
}
