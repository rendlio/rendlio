using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Rendlio.NumberFormats;

namespace Rendlio.Cli;

/// <summary>
/// FS-10 §2's <c>--regional-profile</c>, resolved: a shipped preset, a
/// <c>windows-default:&lt;culture&gt;</c> derived here from .NET, or a JSON file the user wrote.
/// </summary>
/// <remarks>
/// <para><b>This is the host, and that is the whole point.</b> FS-00 §3 R4 forbids engine code to
/// read the machine it runs on, so every path below ends in a <see cref="RegionalProfile"/> value
/// handed across the boundary — the same shape as <c>--reference-date</c>, which the host resolves
/// from a clock the engine may not touch.</para>
/// <para><b>The presets are embedded, not looked up on disk.</b> They are
/// <c>spec/regional-profiles/*.json</c>, pulled in by an <c>EmbeddedResource</c> item in this
/// project file — the same arrangement, and for the same reasons, as <c>Rendlio.Layout</c>'s
/// <c>spec/icons/cf-icons.json</c>: no search order to document, no deployment in which a preset is
/// missing or has been edited, and a single-file publish cannot lose them.</para>
/// <para><b>Every refusal is exit 3 and names the value.</b> A preset that does not exist, a file
/// that will not parse, a field a schema rule rejects, a pattern FS-02 §16.4 has no measured
/// translation for — each is a usage error carrying what was typed, because the alternative to
/// refusing is rendering dates composed from something nobody stated (FS-00 §3 R2). The third of
/// those is <see cref="RegionalProfileSchema"/>'s, which holds a document to the schema this
/// assembly ships rather than to a second copy of its rules written here.</para>
/// </remarks>
internal static class RegionalProfiles
{
    /// <summary>
    /// The prefix that asks this host to derive a profile from .NET's own data for a culture.
    /// </summary>
    /// <remarks>
    /// <para>A convenience with a stated cost, which is why it is spelled out on the command line
    /// rather than being what a bare culture tag quietly means: the values would come from the
    /// host's ICU build, so two machines could resolve <c>windows-default:de-CH</c> differently,
    /// and the report's <c>regionalProfile</c> digest is what makes that visible rather than
    /// silent.</para>
    /// <para><b>In a build of this repo it is always refused, and the refusal is the design rather
    /// than a gap.</b> <c>Directory.Build.props</c> sets <c>InvariantGlobalization</c> for every
    /// executable — that is the switch whose whole purpose is that "engine output must never vary
    /// with the host machine's culture or ICU version" — so the CLI has no locale database to
    /// derive from and <see cref="CultureInfo.GetCultureInfo(string)"/> throws for every tag but
    /// the invariant one. The grammar keeps the form because the <em>question</em> it asks is a
    /// real one and a user who types it deserves to be told where the answer lives, which is what
    /// <see cref="TryDerive"/>'s message does: a shipped preset, or a file that
    /// <c>tools/gen-regional-profiles</c> writes from a <c>pwsh</c> that does have ICU. FS-10 §2's
    /// row says the same thing to the same user.</para>
    /// </remarks>
    internal const string WindowsDefaultPrefix = "windows-default:";

    /// <summary>The prefix of every embedded preset's resource name.</summary>
    internal const string ResourcePrefix = "Rendlio.Cli.regional-profiles.";

    /// <summary>Where the presets are committed, for error messages and for the tests.</summary>
    internal const string SourceDirectory = "spec/regional-profiles";

    /// <summary>
    /// The shipped presets by name, ordinal — the file stems of <see cref="SourceDirectory"/>.
    /// </summary>
    internal static IReadOnlyDictionary<string, RegionalProfile> Presets => Embedded.Value;

    /// <summary>
    /// The preset names, ordinal-ascending, for the usage message a bad name earns.
    /// </summary>
    /// <remarks>
    /// Computed inside <see cref="Embedded"/> rather than held in a static field here, and the
    /// distinction is load-bearing rather than stylistic: an eager field on this type would run
    /// <see cref="Embedded"/>'s initialiser — every shipped preset parsed and validated against the
    /// schema — <em>during</em> this type's, so the cost of the catalogue would be paid by every run
    /// that so much as names this class. Lazy, it is paid by the runs that pass
    /// <c>--regional-profile</c> and by no others, which is the same reason
    /// <see cref="Embedded"/>'s own remarks give for nesting it.
    /// </remarks>
    internal static IReadOnlyList<string> PresetNames => Embedded.Names;

    /// <summary>
    /// Resolves what <c>--regional-profile</c> carried.
    /// </summary>
    /// <param name="value">A preset name, <c>windows-default:&lt;culture&gt;</c>, or a path.</param>
    /// <param name="profile">The resolved profile, on success.</param>
    /// <param name="why">Why the value was refused, on failure — a fragment for FS-10 §4's message.</param>
    /// <returns>Whether the value resolved.</returns>
    /// <remarks>
    /// <para><b>The order is preset, then prefix, then path</b>, and it is not a search: a name that
    /// is a preset is a preset, full stop. A shipped name can never be shadowed by a file that
    /// happens to sit in the working directory, which is the failure mode a search order has and a
    /// dispatch does not — and it is why a user who wants their own <c>de-CH</c> writes
    /// <c>./de-CH.json</c>, a value that cannot be a preset name because a preset name has no
    /// separator in it.</para>
    /// <para>Composition is attempted here, on every path, and a profile that will not compose is
    /// refused rather than carried. <see cref="BuiltInFormatCodes.Compose"/> is the only thing that
    /// knows which patterns FS-02 §16.4 can translate, so asking it at the boundary is what keeps
    /// "this profile is usable" from being decided twice.</para>
    /// </remarks>
    internal static bool TryResolve(
        string value,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        profile = null;

        if (value.Length == 0)
        {
            why = "a regional profile cannot be empty";
            return false;
        }

        if (Presets.TryGetValue(value, out RegionalProfile? preset))
        {
            return Composable(preset, out profile, out why);
        }

        if (value.StartsWith(WindowsDefaultPrefix, StringComparison.Ordinal))
        {
            return TryDerive(value[WindowsDefaultPrefix.Length..], out profile, out why);
        }

        if (!value.Contains('/', StringComparison.Ordinal)
            && !value.Contains('\\', StringComparison.Ordinal)
            && !value.EndsWith(".json", StringComparison.Ordinal))
        {
            // A bare word that is not a preset. Refused as a NAME rather than attempted as a
            // relative path, so the message can print the set the user meant to pick from instead
            // of a file-not-found for a file they never meant to name.
            why = "the shipped profiles are " + string.Join(", ", PresetNames)
                + ", or " + WindowsDefaultPrefix + "<culture>, or a path to a profile file ("
                + SourceDirectory + "/README.md)";
            return false;
        }

        return TryReadFile(value, out profile, out why);
    }

    /// <summary>
    /// A shipped preset and nothing else: for the .NET library, where a name and a file are two options (FS-14 §4).
    /// </summary>
    /// <param name="name">The name of a preset.</param>
    /// <param name="profile">The profile, on success.</param>
    /// <param name="why">Why there is none, on failure.</param>
    /// <returns>Whether there is a preset of that name.</returns>
    /// <remarks>
    /// <see cref="WindowsDefaultPrefix"/> is no name either. Every command line refuses that form because its
    /// executable has no locale database, and a program that uses the library has one: it would get the settings of
    /// whichever computer it runs on.
    /// </remarks>
    internal static bool TryPreset(
        string name,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        if (Presets.TryGetValue(name, out RegionalProfile? preset))
        {
            return Composable(preset, out profile, out why);
        }

        profile = null;
        why = "the built-in profiles are " + string.Join(", ", PresetNames);
        return false;
    }

    /// <summary>
    /// Parses one profile document — the shape <c>schemas/regional-profile.v1.schema.json</c>
    /// describes, with every field required.
    /// </summary>
    /// <param name="utf8">The document's bytes.</param>
    /// <param name="origin">What to name in a message: a path, or a preset's resource.</param>
    /// <param name="profile">The parsed profile, on success.</param>
    /// <param name="why">Why it was refused, on failure.</param>
    /// <returns>Whether the document parsed.</returns>
    /// <remarks>
    /// <para><b>The schema decides what a document may say</b> — <see cref="RegionalProfileSchema"/>
    /// holds it to the shipped <c>schemas/regional-profile.v1.schema.json</c> before a field is
    /// read, so "malformed" in FS-10 §2's row means what that document says and not what this
    /// method happens to check. Both routes in pass through here, and the two deserve different
    /// treatment: a user's file is a usage error (exit 3, the message below), while a shipped preset
    /// that broke a rule is a broken build, which is what <see cref="Embedded"/> turns the same
    /// <c>false</c> into.</para>
    /// <para>Read field by field against the schema's own names rather than deserialized onto the
    /// record, for two reasons a reader should not have to derive. A missing field would otherwise
    /// arrive as a default — an empty separator, a zero LCID — and a profile is a record of a
    /// machine, so a silent default is a claim about a machine nobody made. And the schema names the
    /// fields in camelCase where the record names them in Pascal, so a matching policy would be a
    /// third place that has to agree with the schema.</para>
    /// </remarks>
    internal static bool TryParse(
        ReadOnlySpan<byte> utf8,
        string origin,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        profile = null;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8.ToArray());
        }
        catch (JsonException parse)
        {
            why = $"'{origin}' is not valid JSON: {parse.Message}";
            return false;
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                why = $"'{origin}' is not a JSON object";
                return false;
            }

            if (!RegionalProfileSchema.Shipped.TryValidate(root, origin, out why))
            {
                return false;
            }

            profile = new RegionalProfile(
                Name: Text(root, "name"),
                Culture: Text(root, "culture"),
                Lcid: Number(root, "lcid"),
                ShortDate: Text(root, "shortDate"),
                LongDate: Text(root, "longDate"),
                ShortTime: Text(root, "shortTime"),
                LongTime: Text(root, "longTime"),
                DateSeparator: Text(root, "dateSeparator"),
                TimeSeparator: Text(root, "timeSeparator"),
                ListSeparator: Text(root, "listSeparator"),
                DecimalSeparator: Text(root, "decimalSeparator"),
                GroupSeparator: Text(root, "groupSeparator"),
                CurrencySymbol: Text(root, "currencySymbol"),
                CurrencyPositivePattern: Number(root, "currencyPositivePattern"),
                CurrencyNegativePattern: Number(root, "currencyNegativePattern"),
                Am: Text(root, "am"),
                Pm: Text(root, "pm"),
                FirstDayOfWeek: Number(root, "firstDayOfWeek"));
        }

        why = null;
        return true;
    }

    /// <summary>A validated document's string field.</summary>
    /// <remarks>
    /// Total after <see cref="RegionalProfileSchema.TryValidate"/> has passed the document, and
    /// deliberately written to throw rather than to re-check: the field is present because the
    /// schema requires it and it is a string because the schema declares it, so a guard here would
    /// be a second opinion on a question already settled — one that could go on looking right while
    /// the check that matters was removed.
    /// </remarks>
    private static string Text(JsonElement root, string name) => root.GetProperty(name).GetString()!;

    /// <summary>A validated document's integer field — total for the reason <see cref="Text"/> is.</summary>
    private static int Number(JsonElement root, string name) => root.GetProperty(name).GetInt32();

    /// <summary>
    /// Derives a profile from .NET's data for a culture — the <c>windows-default:</c> arm.
    /// </summary>
    /// <remarks>
    /// <b>Not a document, so not held to the document schema.</b>
    /// <c>schemas/regional-profile.v1.schema.json</c> describes the file form, and this arm builds a
    /// value from <see cref="CultureInfo"/> instead — nothing here was written by a user, so there
    /// is nothing to refuse them for. It would not pass either: the name below carries the
    /// <c>windows-default:</c> prefix, and the schema's <c>name</c> pattern admits no colon. That is
    /// deliberate on both sides. The prefix says in the report's own echo which arm produced the
    /// profile, and the pattern exists to keep FS-10 §7.1's <c>&lt;name&gt;@&lt;digest&gt;</c> id
    /// unambiguous — a job a colon does not threaten and an <c>@</c> does.
    /// </remarks>
    private static bool TryDerive(
        string tag,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        profile = null;

        CultureInfo culture;
        try
        {
            culture = CultureInfo.GetCultureInfo(tag);
        }
        catch (CultureNotFoundException)
        {
            // Two different facts reach this arm and the message names both, because a user
            // cannot tell them apart from the outside. A build of this repo is compiled with
            // InvariantGlobalization, so EVERY tag lands here — see this type's remarks on
            // WindowsDefaultPrefix — and a build that was not would land here only for a tag its
            // ICU has no data for. Either way the route forward is the same two options.
            why = $"'{tag}' cannot be derived on this build: it has no locale database "
                + "(InvariantGlobalization), so there are no regional settings to read. Name one of "
                + "the shipped profiles (" + string.Join(", ", PresetNames)
                + "), or write a profile file — tools/gen-regional-profiles/gen-regional-profiles.ps1 "
                + "generates one for any locale";
            return false;
        }

        if (culture.IsNeutralCulture || culture.Equals(CultureInfo.InvariantCulture))
        {
            // A neutral culture has no country and therefore no regional settings to record. Left
            // to CultureInfo it would silently resolve to some default region's, which is exactly
            // the unstated answer this whole option exists to remove.
            why = $"'{tag}' is a neutral culture and states no regional settings; name a specific one "
                + "(a country, e.g. de-CH rather than de)";
            return false;
        }

        DateTimeFormatInfo dates = culture.DateTimeFormat;
        NumberFormatInfo numbers = culture.NumberFormat;

        var derived = new RegionalProfile(
            Name: WindowsDefaultPrefix + culture.Name,
            Culture: culture.Name,
            Lcid: culture.LCID,
            ShortDate: dates.ShortDatePattern,
            LongDate: dates.LongDatePattern,
            ShortTime: dates.ShortTimePattern,
            LongTime: dates.LongTimePattern,
            DateSeparator: dates.DateSeparator,
            TimeSeparator: dates.TimeSeparator,
            ListSeparator: culture.TextInfo.ListSeparator,
            DecimalSeparator: numbers.NumberDecimalSeparator,
            GroupSeparator: numbers.NumberGroupSeparator,
            CurrencySymbol: numbers.CurrencySymbol,
            CurrencyPositivePattern: numbers.CurrencyPositivePattern,
            CurrencyNegativePattern: numbers.CurrencyNegativePattern,
            Am: dates.AMDesignator,
            Pm: dates.PMDesignator,
            FirstDayOfWeek: (int)dates.FirstDayOfWeek);

        return Composable(derived, out profile, out why);
    }

    /// <summary>Reads a profile file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="profile">The profile, on success.</param>
    /// <param name="why">Why the file gives none, on failure.</param>
    /// <returns>Whether the file holds a profile that can be used.</returns>
    internal static bool TryReadFile(
        string path,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        profile = null;

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            why = $"'{path}' could not be read: {failure.Message}";
            return false;
        }

        return TryParse(bytes, path, out RegionalProfile? parsed, out why)
            && Composable(parsed, out profile, out why);
    }

    /// <summary>
    /// Composes the profile once, at the boundary, so a pattern FS-02 §16.4 cannot translate is a
    /// usage error before a workbook is opened rather than an exception mid-render.
    /// </summary>
    private static bool Composable(
        RegionalProfile candidate,
        [NotNullWhen(true)] out RegionalProfile? profile,
        [NotNullWhen(false)] out string? why)
    {
        try
        {
            BuiltInFormatCodes.Compose(candidate);
        }
        catch (ArgumentException refused)
        {
            profile = null;
            why = refused.Message;
            return false;
        }

        profile = candidate;
        why = null;
        return true;
    }

    /// <summary>
    /// Holds the one parse of the embedded presets.
    /// </summary>
    /// <remarks>
    /// A nested type for the reason <c>CfIcons.Bundled</c> gives: static field initialisers run in
    /// declaration order, so an initialiser that reaches other statics is order-dependent in a way
    /// nothing in the file signals. Nesting it makes the order irrelevant and keeps the read lazy —
    /// a run that passes no <c>--regional-profile</c> never touches it.
    /// </remarks>
    private static class Embedded
    {
        internal static IReadOnlyDictionary<string, RegionalProfile> Value { get; } = Read();

        internal static IReadOnlyList<string> Names { get; } =
            [.. Value.Keys.OrderBy(static name => name, StringComparer.Ordinal)];

        private static Dictionary<string, RegionalProfile> Read()
        {
            Assembly self = typeof(RegionalProfiles).Assembly;
            var presets = new Dictionary<string, RegionalProfile>(StringComparer.Ordinal);

            foreach (string resource in self.GetManifestResourceNames()
                .Where(static name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                .OrderBy(static name => name, StringComparer.Ordinal))
            {
                using Stream stream = self.GetManifestResourceStream(resource)!;
                byte[] buffer = new byte[stream.Length];
                stream.ReadExactly(buffer);

                if (!TryParse(buffer, resource, out RegionalProfile? profile, out string? why))
                {
                    // A shipped preset that will not parse is a broken build, not a user error:
                    // these files are validated by the suite and embedded by the project file.
                    throw new InvalidOperationException(
                        $"Rendlio.Cli carries an unreadable regional preset. {why} "
                        + $"It is one of '{SourceDirectory}/', pulled in by an EmbeddedResource item "
                        + "in the project file.");
                }

                presets[profile.Name] = profile;
            }

            return presets;
        }
    }
}
