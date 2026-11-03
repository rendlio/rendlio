namespace Rendlio.Licensing.Tests;

/// <summary>
/// FS-15 §4's discovery order, and the one heuristic inside it.
/// </summary>
/// <remarks>
/// <para>
/// The order is five numbered steps and "first match wins, no merging", which makes almost every
/// case here a statement about what did <em>not</em> happen: a licence in the environment must not
/// be reached when a path was named, a licence in the home directory must not be reached when the
/// working directory has one. So each case sets up every source at once and asserts which one was
/// read, rather than setting up one at a time and asserting it was found.
/// </para>
/// <para>
/// Nothing here touches the process's own environment, working directory or home directory:
/// <see cref="LicenseProbe"/> takes all four inputs as values precisely so a test does not have to,
/// and xUnit runs test classes in parallel.
/// </para>
/// </remarks>
public sealed class LicenseDiscoveryTests
{
    /// <summary>
    /// All four of FS-15 §4's sources, present at once and each carrying a different text.
    /// </summary>
    /// <remarks>
    /// Every ordering case starts here and removes one source, so what each asserts is which of the
    /// remaining four was <em>chosen</em> rather than merely that a source was found. Four distinct
    /// texts, so a resolver that read the right file for the wrong reason is still caught.
    /// </remarks>
    private sealed class FourSources : IDisposable
    {
        private readonly TempDirectory _named = new();
        private readonly TempDirectory _working = new();
        private readonly TempDirectory _home = new();

        internal FourSources()
        {
            _working.WriteLicenceFile(WorkingText);

            string profile = Path.Combine(_home.Path, LicenseProbe.HomeDirectoryName);
            Directory.CreateDirectory(profile);
            File.WriteAllText(Path.Combine(profile, LicenseProbe.FileName), HomeText);

            Probe = new LicenseProbe(
                _named.Write("named.license", ExplicitText),
                _named.Write("environment.license", EnvironmentText),
                _working.Path,
                _home.Path);
        }

        internal const string ExplicitText = "explicit";

        internal const string EnvironmentText = "environment";

        internal const string WorkingText = "working";

        internal const string HomeText = "home";

        internal LicenseProbe Probe { get; }

        public void Dispose()
        {
            _named.Dispose();
            _working.Dispose();
            _home.Dispose();
        }
    }

    [Fact]
    public void An_explicit_path_wins_over_every_other_source()
    {
        using var sources = new FourSources();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(sources.Probe);

        Assert.Equal(LicenseSourceKind.Explicit, candidate.Source.Kind);
        Assert.Equal(FourSources.ExplicitText, candidate.Text?.Trim());
    }

    [Fact]
    public void The_environment_wins_over_the_two_file_probes()
    {
        using var sources = new FourSources();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(sources.Probe with { ExplicitPath = null });

        Assert.Equal(LicenseSourceKind.Environment, candidate.Source.Kind);
        Assert.Equal(FourSources.EnvironmentText, candidate.Text?.Trim());
    }

    [Fact]
    public void The_working_directory_wins_over_the_home_directory()
    {
        using var sources = new FourSources();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            sources.Probe with { ExplicitPath = null, EnvironmentValue = null });

        Assert.Equal(LicenseSourceKind.WorkingDirectory, candidate.Source.Kind);
        Assert.Equal(FourSources.WorkingText, candidate.Text?.Trim());
    }

    [Fact]
    public void The_home_directory_is_the_last_probe()
    {
        using var sources = new FourSources();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            sources.Probe with { ExplicitPath = null, EnvironmentValue = null, WorkingDirectory = null });

        Assert.Equal(LicenseSourceKind.HomeDirectory, candidate.Source.Kind);
        Assert.Equal(FourSources.HomeText, candidate.Text?.Trim());
    }

    [Fact]
    public void Nothing_anywhere_is_no_source_at_all()
    {
        using var working = new TempDirectory();
        using var home = new TempDirectory();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            new LicenseProbe(null, null, working.Path, home.Path));

        Assert.Equal(LicenseSourceKind.None, candidate.Source.Kind);
        Assert.Null(candidate.Text);
        Assert.Same(LicenseSource.NotFound, candidate.Source);
    }

    [Fact]
    public void An_empty_environment_variable_is_an_unset_one()
    {
        // Every shell that has exported a value it did not have has exported the empty string.
        // Matching on it would make an unset-but-exported variable a source with nothing in it,
        // which is W9002 for a licence the user never named.
        using var working = new TempDirectory();
        working.WriteLicenceFile("working");

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            new LicenseProbe(null, string.Empty, working.Path, null));

        Assert.Equal(LicenseSourceKind.WorkingDirectory, candidate.Source.Kind);
    }

    [Fact]
    public void A_raw_jws_in_the_variable_is_read_as_the_licence()
    {
        // The LIC/env-raw-jws vector, through §4 item 2, with no file anywhere: the working and
        // home directories are real and empty, so a resolver that had fallen through to them would
        // reach item 5 rather than this.
        using var working = new TempDirectory();
        using var home = new TempDirectory();
        string licence = File.ReadAllText(RepoPaths.LicenceInput(LicenseVectors.EnvRawJws)).Trim();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            new LicenseProbe(null, licence, working.Path, home.Path));

        Assert.Equal(LicenseSourceKind.Environment, candidate.Source.Kind);
        Assert.Equal(licence, candidate.Text);
        Assert.Equal(LicenseProbe.EnvironmentVariable, candidate.Source.Description);
    }

    [Fact]
    public void A_path_in_the_variable_is_read_off_disk()
    {
        // The LIC/env-path vector, reached through a path the test writes it to. The filename is
        // the test's choice on purpose: §4 item 2 puts no constraint on it — that is items 3 and
        // 4's business — so a fixed name here would pin something the FS does not say.
        using var root = new TempDirectory();
        string licence = File.ReadAllText(RepoPaths.LicenceInput(LicenseVectors.EnvPath)).Trim();
        string path = root.Write("acme.v1.license", licence);

        LicenseCandidate candidate = LicenseDiscovery.Resolve(new LicenseProbe(null, path, null, null));

        Assert.Equal(LicenseSourceKind.Environment, candidate.Source.Kind);
        Assert.Equal(licence, candidate.Text?.Trim());
        Assert.Equal(path, candidate.Source.Description);
    }

    [Theory]
    [MemberData(nameof(HeuristicCases))]
    public void The_raw_jws_heuristic_is_each_of_its_three_tests(string value, bool raw, string why)
    {
        Assert.True(LicenseDiscovery.IsRawJws(value) == raw, $"{why}: {value}");
    }

    /// <summary>
    /// FS-15 §4 item 2's three tests, each shown to be load-bearing by a value that fails only it.
    /// </summary>
    /// <returns>Value, whether it is a raw JWS, and why.</returns>
    /// <remarks>
    /// <para>
    /// The Windows path is the case §15 names outright, and it is the one the third test exists
    /// for: two dots is a spelling many real filenames have. Both separators are excluded rather
    /// than the running platform's, so the same variable means the same thing on a Linux container
    /// built from a Windows checkout.
    /// </para>
    /// <para>
    /// <strong>A row that says "saved by the <em>n</em>th test" has to fail that test and no
    /// other</strong>, or the clause it is written for could be deleted with this theory still
    /// green — which is what "each shown to be load-bearing" means and is not something a reader
    /// can check by eye. So <c>eyJh.eyJs.c2ln\sig</c> and <c>eyJdir\acme.v1.license</c> both carry
    /// the <c>eyJ</c> prefix and exactly two dots, and the backslash is the only thing wrong with
    /// either; the second is the §15 case in the spelling a real Windows path would have.
    /// </para>
    /// </remarks>
    public static TheoryData<string, bool, string> HeuristicCases()
    {
        var data = new TheoryData<string, bool, string>
        {
            { "eyJh.eyJs.c2ln", true, "all three tests pass" },
            { "abcd.efgh.ijkl", false, "does not start with eyJ" },
            { "eyJh.eyJs", false, "one dot, not two" },
            { "eyJh.eyJs.c2ln.extra", false, "three dots, not two" },
            { "eyJheyJsc2ln", false, "no dots at all" },
            { "/etc/rendlio/eyJh.eyJs.c2ln", false, "a POSIX path, by its separator" },
            { @"C:\licences\acme.v1.license", false, "a Windows path whose dots are a version suffix" },
            { @"eyJh.eyJs.c2ln\sig", false, "two dots and an eyJ prefix, saved by the backslash test" },
            { @"eyJdir\acme.v1.license", false, "a Windows path that also starts eyJ, saved by the backslash test" },
            { "eyJh/eyJs.c2ln.sig", false, "an eyJ-prefixed path with two dots, saved by the slash test" },
            { " eyJh.eyJs.c2ln", false, "a leading space: §4 tests the value, not a trimmed copy" },
        };

        return data;
    }

    [Fact]
    public void A_file_that_is_not_there_is_not_a_match()
    {
        // Items 3 and 4 are probes, so an absent file carries on down the order. This is the one
        // place the order's shape shows: the home directory answers because the working one did
        // not, rather than because it was asked first.
        using var working = new TempDirectory();
        using var home = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(home.Path, LicenseProbe.HomeDirectoryName));
        File.WriteAllText(
            Path.Combine(home.Path, LicenseProbe.HomeDirectoryName, LicenseProbe.FileName),
            "home");

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            new LicenseProbe(null, null, working.Path, home.Path));

        Assert.Equal(LicenseSourceKind.HomeDirectory, candidate.Source.Kind);
    }

    [Fact]
    public void An_explicit_path_that_is_not_there_still_matches()
    {
        // FS-15 §17 OPEN-9's fallback, at the discovery layer: the user named this file, so the
        // order stops here rather than looking somewhere else. Falling through would let a typo in
        // --license be answered by whatever licence happened to be in the working directory.
        using var root = new TempDirectory();
        using var working = new TempDirectory();
        working.WriteLicenceFile("working");

        LicenseCandidate candidate = LicenseDiscovery.Resolve(
            new LicenseProbe(Path.Combine(root.Path, "absent.license"), null, working.Path, null));

        Assert.Equal(LicenseSourceKind.Explicit, candidate.Source.Kind);
        Assert.Null(candidate.Text);
    }

    [Fact]
    public void A_directory_named_as_a_licence_is_present_and_unreadable()
    {
        // --license . is a user pointing at something. Reporting it as "no licence found" would
        // answer W9001 to someone who supplied a flag, which tells them nothing about their typo.
        using var root = new TempDirectory();

        LicenseCandidate candidate = LicenseDiscovery.Resolve(new LicenseProbe(root.Path, null, null, null));

        Assert.Equal(LicenseSourceKind.Explicit, candidate.Source.Kind);
        Assert.Null(candidate.Text);
    }

    [Fact]
    public void A_file_larger_than_the_cap_is_read_no_further_than_one_byte_past_it()
    {
        // §5 step 2's cap is the licence's, and discovery is what keeps a hostile file from being
        // read into memory before anything has decided anything. One byte past the cap is exactly
        // enough for step 2 to see an oversized candidate and give it its own verdict — hand it the
        // cap itself and the file would arrive legal-sized and be refused as `malformed`.
        using var working = new TempDirectory();
        working.WriteLicenceFile(new string('e', LicenseSignatureVerifier.MaximumSizeBytes + 4096));

        LicenseCandidate candidate = LicenseDiscovery.Resolve(new LicenseProbe(null, null, working.Path, null));

        Assert.NotNull(candidate.Text);
        Assert.Equal(LicenseSignatureVerifier.MaximumSizeBytes + 1, candidate.Text.Length);
        Assert.Equal(
            LicenseSignatureVerdict.TooLarge,
            LicenseSignatureVerifier.Verify(candidate.Text, TestKeys.Trusted).Verdict);
    }

    [Fact]
    public void A_probe_with_no_home_directory_skips_that_step()
    {
        // Environment.GetFolderPath answers the empty string on a host with no profile directory,
        // and LicenseProbe.FromProcess carries that through as null. Path.Combine against an empty
        // root would have produced a relative path — a probe of ".rendlio/" under whatever the
        // current directory happens to be, which is not a step §4 has.
        LicenseCandidate candidate = LicenseDiscovery.Resolve(new LicenseProbe(null, null, null, null));

        Assert.Equal(LicenseSourceKind.None, candidate.Source.Kind);
    }

    [Fact]
    public void The_probe_this_process_would_run_reads_the_documented_variable()
    {
        // FromProcess is the one place in src/Rendlio.Licensing that touches the environment, and
        // what it reads is fixed by §4: the family-scoped variable name, the current directory, and
        // the user profile. Asserted through the process rather than by inspection because the
        // failure this guards against is a rename that compiles.
        var probe = LicenseProbe.FromProcess();

        Assert.Equal("RENDLIO_LICENSE", LicenseProbe.EnvironmentVariable);
        Assert.Equal(Environment.GetEnvironmentVariable("RENDLIO_LICENSE"), probe.EnvironmentValue);
        Assert.Equal(Directory.GetCurrentDirectory(), probe.WorkingDirectory);
        Assert.Null(probe.ExplicitPath);

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal(home.Length == 0 ? null : home, probe.HomeDirectory);
    }

    [Fact]
    public void The_probe_carries_the_current_filename_and_no_legacy_one()
    {
        // §4's probe list is compiled into every release binary and cannot be withdrawn from builds
        // already in the field, so what it looks for is worth an assertion rather than only a
        // document contract. Fs15FilenameContractTests guards the prose; this guards the constant.
        Assert.Equal("Rendlio.Sheets.license", LicenseProbe.FileName);
        Assert.Equal(".rendlio", LicenseProbe.HomeDirectoryName);
    }
}
