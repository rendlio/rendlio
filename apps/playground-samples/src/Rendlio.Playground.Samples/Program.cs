using System.Globalization;

namespace Rendlio.Playground.Samples;

/// <summary>
/// The release-time entry point: <c>generate</c> builds the FS-16 §3.3 gallery from the public
/// sample set, <c>fixtures</c> rebuilds the sample workbooks from their recipe.
/// </summary>
/// <remarks>
/// <para>Two verbs, and only the first one runs in the pipeline. <c>fixtures</c> exists so that
/// "regenerating produces the same workbooks" is a command somebody can run rather than a sentence
/// in a README, and so the committed <c>.xlsx</c> files have a checked-in provenance instead of
/// being binaries that appeared in a commit.</para>
/// <para>Nothing here reaches a network, a clock or a random source, and nothing takes a
/// credential. Uploading the gallery is deliberately NOT one of the verbs: the samples container
/// lives in the playground's subscription, engine-repo CI has no identity there, and deploys run
/// from <c>Rendlio/ops</c> through its own identities. This tool produces the tree; the ops repo
/// publishes it. See <c>apps/playground-samples/README.md</c>.</para>
/// </remarks>
internal static class Program
{
    private const string GenerateVerb = "generate";
    private const string FixturesVerb = "fixtures";

    /// <summary>Runs one verb.</summary>
    /// <param name="args">The command line.</param>
    /// <returns>0 on success, 1 on a refusal, 2 on a usage error.</returns>
    internal static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        string verb = args.Length == 0 ? string.Empty : args[0];
        try
        {
            return verb switch
            {
                GenerateVerb => Generate(Options.Parse(args.AsSpan(1))),
                FixturesVerb => Fixtures(Options.Parse(args.AsSpan(1))),
                _ => Usage(verb),
            };
        }
        catch (SampleGenerationException exception)
        {
            Console.Error.WriteLine("rendlio-samples: " + exception.Message);
            return 1;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine("rendlio-samples: " + exception.Message);
            return 2;
        }
    }

    private static int Generate(Options options)
    {
        string output = options.RequiredDirectory("--out");
        var request = new SampleGeneration.Request(
            Path.GetFullPath(options.Required("--cli", "CLI_UNDER_TEST")),
            CliKinds.Parse(options.Optional("--kind", CliKinds.EnvironmentVariable)),
            Path.GetFullPath(options.Optional("--fixtures", null) ?? LanePaths.Fixtures),
            Path.GetFullPath(options.Optional("--schema", null) ?? LanePaths.ReportSchema),
            output,
            ReadAssetBase(options.Optional("--base", "PLAY_SAMPLES_BASE_URL")));

        options.RefuseUnknown();

        SampleGeneration.Outcome outcome = SampleGeneration.Run(request, Console.Out);

        Console.Out.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"wrote {outcome.Entries.Count} sample(s) and {outcome.DocumentPath}"));

        if (outcome.GalleryPath is null)
        {
            Console.Out.WriteLine(
                "no --base was given, so the FS-16 §3.3 gallery was not written: the tree is "
                + "host-free and the origin is the samples container's, which ops configures.");
        }
        else
        {
            Console.Out.WriteLine("wrote " + outcome.GalleryPath);
        }

        return 0;
    }

    private static int Fixtures(Options options)
    {
        string output = Path.GetFullPath(options.Optional("--out", null) ?? LanePaths.Fixtures);
        options.RefuseUnknown();

        Directory.CreateDirectory(output);
        foreach ((string fileName, byte[] content) in SampleWorkbooks.BuildAll())
        {
            string path = Path.Combine(output, fileName);
            File.WriteAllBytes(path, content);
            Console.Out.WriteLine(
                string.Create(CultureInfo.InvariantCulture, $"wrote {path} ({content.Length} bytes)"));
        }

        return 0;
    }

    /// <summary>
    /// Validates the asset base against the rule the SERVICE applies to
    /// <c>PLAY_SAMPLES_BASE_URL</c> (<c>PlaygroundSettings.ReadSamplesBaseUrl</c>), so this tool
    /// cannot emit a gallery built on a base the service would refuse to boot with.
    /// </summary>
    private static Uri? ReadAssetBase(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        string value = configured.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed) || parsed.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException($"--base '{configured}' is not an absolute https URL", nameof(configured));
        }

        if (!string.IsNullOrEmpty(parsed.Query) || !string.IsNullOrEmpty(parsed.Fragment))
        {
            throw new ArgumentException($"--base '{configured}' carries a query or a fragment", nameof(configured));
        }

        // Uri(Uri, string) replaces the last segment of a base that does not end in '/', which would
        // quietly drop the container name from every asset URL.
        if (!value.EndsWith('/'))
        {
            throw new ArgumentException(
                $"--base '{configured}' must end in '/' so asset paths append rather than replace the last segment",
                nameof(configured));
        }

        return parsed;
    }

    private static int Usage(string verb)
    {
        if (verb.Length > 0)
        {
            Console.Error.WriteLine($"rendlio-samples: unknown verb '{verb}'");
        }

        // --out and --cli carry no brackets because both are required, which is what the lane
        // README's option table says. An option with an environment fallback is still required —
        // the fallback decides where the value may come from, not whether one is needed — so the
        // fallbacks are named on their own line rather than by making the option look optional.
        Console.Error.WriteLine(
            $"usage: rendlio-samples {GenerateVerb} --out <dir> --cli <path> [--kind stub|real] "
            + "[--base <https url>] [--fixtures <dir>] [--schema <path>]");
        Console.Error.WriteLine($"       rendlio-samples {FixturesVerb} [--out <dir>]");
        Console.Error.WriteLine(
            $"       --cli may come from CLI_UNDER_TEST, --kind from {CliKinds.EnvironmentVariable}, "
            + "--base from PLAY_SAMPLES_BASE_URL");
        return 2;
    }

    /// <summary>
    /// The command line as name/value pairs, with an environment fallback per option and a refusal
    /// for anything left over.
    /// </summary>
    /// <remarks>
    /// Hand-rolled because this project takes no packages
    /// (<c>Rendlio.Playground.Samples.csproj</c>), and small enough that that is not a hardship:
    /// six options, all of them <c>--name value</c>.
    /// </remarks>
    private sealed class Options
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        /// <summary>Parses a command line.</summary>
        /// <param name="args">Everything after the verb.</param>
        /// <returns>The options.</returns>
        /// <exception cref="ArgumentException">An argument is not a <c>--name value</c> pair.</exception>
        internal static Options Parse(ReadOnlySpan<string> args)
        {
            var options = new Options();
            for (int index = 0; index < args.Length; index++)
            {
                string name = args[index];
                if (!name.StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"'{name}' is not an option", nameof(args));
                }

                if (index + 1 >= args.Length)
                {
                    throw new ArgumentException($"option '{name}' requires a value", nameof(args));
                }

                if (!options._values.TryAdd(name, args[index + 1]))
                {
                    throw new ArgumentException($"option '{name}' is given twice", nameof(args));
                }

                index++;
            }

            return options;
        }

        /// <summary>An option's value, or its environment fallback, or <see langword="null"/>.</summary>
        /// <param name="name">The option.</param>
        /// <param name="environmentVariable">The fallback variable, or <see langword="null"/> for none.</param>
        /// <returns>The value, if any.</returns>
        internal string? Optional(string name, string? environmentVariable)
        {
            if (_values.Remove(name, out string? value))
            {
                return value;
            }

            return environmentVariable is null
                ? null
                : Environment.GetEnvironmentVariable(environmentVariable);
        }

        /// <summary>An option that must be present.</summary>
        /// <param name="name">The option.</param>
        /// <param name="environmentVariable">The fallback variable, or <see langword="null"/> for none.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ArgumentException">Neither the option nor the variable is set.</exception>
        internal string Required(string name, string? environmentVariable)
        {
            string? value = Optional(name, environmentVariable);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(
                    environmentVariable is null
                        ? $"'{name}' is required"
                        : $"'{name}' is required (or set {environmentVariable})",
                    nameof(name));
            }

            return value;
        }

        /// <summary>A required option naming a directory, returned as a normalised absolute path.</summary>
        /// <param name="name">The option.</param>
        /// <returns>The absolute path, with no trailing separator.</returns>
        /// <exception cref="ArgumentException">The option is not set.</exception>
        internal string RequiredDirectory(string name) =>
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(Required(name, null)));

        /// <summary>Refuses anything the verb did not read.</summary>
        /// <exception cref="ArgumentException">An option was not consumed.</exception>
        internal void RefuseUnknown()
        {
            if (_values.Count > 0)
            {
                throw new ArgumentException(
                    "unknown option(s): " + string.Join(", ", _values.Keys.Order(StringComparer.Ordinal)),
                    nameof(RefuseUnknown));
            }
        }
    }
}
