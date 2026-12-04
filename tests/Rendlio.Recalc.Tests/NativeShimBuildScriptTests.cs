namespace Rendlio.Recalc.Tests;

/// <summary>
/// Holds <c>tools/recalc-shim/build.ps1</c>'s trust-store hook in place, the way
/// <c>Rendlio.Cli.Tests.PlatformSensitivityGateTests</c> holds
/// <c>tools/linux-gate/linux-gate.ps1</c>'s: by reading the script. The native lane is the one gate
/// no test in this solution can run — it wants a container, a Rust toolchain and the network, and
/// FS-00 §11 keeps all three out of the suite — so the alternative to pinning the text is that
/// nothing covers it at all.
/// </summary>
/// <remarks>
/// <para>
/// RE-1316 is the defect these guard. Where HTTPS is inspected — an enterprise proxy, or the
/// scanning anti-virus on the development boxes — every download the container makes is handed a
/// certificate reissued by a root only the host store carries, and the lane dies
/// <c>invalid peer certificate: UnknownIssuer</c> before a line of Rust compiles. The script
/// answers in four steps: export the host roots, probe that the bundle mounts, mount it, and trust
/// it inside the container. Each step is silent when it stops working — a bundle that fails to
/// mount arrives as a directory and the container's <c>[ -f ]</c> guard skips it without a word —
/// so each is asserted separately rather than through one end-to-end outcome nothing here can
/// observe.
/// </para>
/// <para>
/// The first step is asserted because a review round found it was not. Deleting the export block
/// left the other guards green while the fix went inert: the script sets no
/// <c>Set-StrictMode</c>, so an unassigned <c>$RootBundle</c> reads as <c>$null</c>, both
/// <c>if ($RootBundle)</c> guards skip, and every line those guards scan is still textually
/// present — inside the dead branches. A step whose deletion is invisible to the suite is not
/// covered by it, whatever the neighbouring assertions say.
/// </para>
/// <para>
/// Comments are stripped before every scan, and that is load-bearing rather than tidy: the script
/// explains the redirect RE-1316 removed by quoting it, so a scan over raw text would be satisfied
/// by prose describing the very defect it is meant to forbid.
/// </para>
/// </remarks>
public sealed class NativeShimBuildScriptTests
{
    /// <summary>The script under test.</summary>
    private const string BuildScript = "tools/recalc-shim/build.ps1";

    /// <summary>
    /// The variables holding a path on THIS machine. Every one of them has to reach
    /// <c>docker run --volume</c> through <c>ConvertTo-MountPath</c>: the daemon on these boxes is
    /// Rancher Desktop's WSL2 distribution and performs no Windows-path translation, so an
    /// untranslated drive-letter path is refused with <c>invalid volume specification</c> before a
    /// container exists.
    /// </summary>
    private static readonly string[] HostPathVariables = ["$RepoRoot", "$staging", "$RootBundle"];

    /// <summary>
    /// What the BUILD run mounts, and where each lands inside the container. Pinned as pairs
    /// rather than as a list of variables: the mount probe mounts <c>$RootBundle</c> too, at
    /// <c>/probe-roots.pem</c>, so "some <c>--volume</c> line mentions <c>$RootBundle</c>" is
    /// satisfied by a script that probes the bundle and then never gives it to the build. That is
    /// not a hypothetical — it is the mutation this pairing was added to catch.
    /// </summary>
    private static readonly (string Variable, string ContainerPath)[] BuildRunMounts =
    [
        ("$RepoRoot", ":/src:ro"),
        ("$staging", ":/out"),
        ("$RootBundle", ":/host-roots.pem:ro"),
    ];

    /// <summary>
    /// Step (i), the export — the one step whose removal the other guards cannot see, because
    /// everything they read survives inside the <c>if ($RootBundle)</c> branches it silently turns
    /// off. Three things are pinned: that the bundle is built under <c>TEMP</c> rather than in the
    /// checkout, that this machine's root store is what gets read, and that both happen before any
    /// <c>--volume</c> line names the bundle.
    /// </summary>
    [Fact]
    public void The_host_root_store_is_exported_to_a_temp_bundle_before_anything_mounts_it()
    {
        string[] lines = ScriptLines();

        int assigned = Array.FindIndex(
            lines,
            line => line.Contains("$RootBundle =", StringComparison.Ordinal)
                && line.Contains("GetTempPath()", StringComparison.Ordinal));

        int store = Array.FindIndex(
            lines,
            line => line.Contains(@"Cert:\LocalMachine\Root", StringComparison.Ordinal));

        int written = Array.FindIndex(
            lines,
            line => line.Contains("WriteAllText($RootBundle", StringComparison.Ordinal));

        (assigned >= 0 && store >= 0 && written >= 0).ShouldBeTrue(
            $"{BuildScript} no longer exports this machine's trusted roots (path={assigned}, "
                + $"store={store}, write={written}). Without the export `$RootBundle` is never "
                + "assigned, and the script sets no `Set-StrictMode`: it reads as `$null`, both "
                + "`if ($RootBundle)` guards skip, `/host-roots.pem` never reaches the build run, "
                + "and the lane is back to `invalid peer certificate: UnknownIssuer` (RE-1316) "
                + "with every line the other guards scan still textually present inside a dead "
                + "branch.");

        int firstMount = Array.FindIndex(
            lines,
            line => line.Contains("--volume", StringComparison.Ordinal)
                && line.Contains("$RootBundle", StringComparison.Ordinal));

        // Self-check: the ordering assertion below is vacuous if nothing mounts the bundle at all.
        // Where it is mounted is the mount test's business, not this one's.
        firstMount.ShouldBeGreaterThan(
            -1,
            $"{BuildScript} exports a root bundle and then mounts it nowhere.");

        (assigned < firstMount && store < firstMount && written < firstMount).ShouldBeTrue(
            $"{BuildScript} mounts the root bundle at line index {firstMount}, ahead of the export "
                + $"that produces it (path={assigned}, store={store}, write={written}). A "
                + "`--volume` whose host side does not exist yet is not refused: the daemon "
                + "creates it as a DIRECTORY, so the container's `[ -f /host-roots.pem ]` is "
                + "false and skips the trust block in silence — the same failure as no hook at "
                + "all, minus the error message.");
    }

    [Fact]
    public void Every_host_path_the_build_mounts_is_translated_and_the_root_bundle_is_one_of_them()
    {
        string[] volumes =
        [
            .. ScriptLines().Where(line => line.Contains("--volume", StringComparison.Ordinal)),
        ];

        // Self-check: a script that no longer builds a `--volume` argument this way would leave
        // every scan below sweeping an empty list and passing.
        volumes.Length.ShouldBeGreaterThan(0);

        List<string> untranslated = [];

        foreach (string line in volumes)
        {
            foreach (string variable in HostPathVariables)
            {
                if (!line.Contains(variable, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!line.Contains("ConvertTo-MountPath", StringComparison.Ordinal))
                {
                    untranslated.Add($"{variable}: {line.Trim()}");
                }
            }
        }

        (untranslated.Count == 0).ShouldBeTrue(
            $"{BuildScript} hands a host path to `docker run --volume` without translating it: "
                + string.Join(" | ", untranslated)
                + ". A WSL daemon refuses a drive-letter path outright, exit 125, before the "
                + "container starts.");

        foreach ((string variable, string containerPath) in BuildRunMounts)
        {
            volumes.Any(line =>
                line.Contains(variable, StringComparison.Ordinal)
                && line.Contains(containerPath, StringComparison.Ordinal))
                .ShouldBeTrue(
                    $"No `--volume` line in {BuildScript} mounts {variable} at {containerPath}. "
                        + "The root bundle is how the container gets this box's trusted roots, "
                        + "and without it on the BUILD run every rustup download and every cargo "
                        + "fetch fails `invalid peer certificate: UnknownIssuer` on a box whose "
                        + "HTTPS is inspected (RE-1316) — a bundle the probe mounts and the build "
                        + "does not is exactly as broken as no bundle at all.");
        }

        // The negative control. `$CacheVolume` is a NAMED DOCKER VOLUME rather than a path on this
        // host, so translating it would be wrong — and if the scan above ever starts matching it,
        // the scan has stopped discriminating between the two kinds of mount.
        string[] namedVolume =
        [
            .. volumes.Where(line => line.Contains("CacheVolume", StringComparison.Ordinal)),
        ];

        namedVolume.Length.ShouldBeGreaterThan(0);
        namedVolume.All(line => !line.Contains("ConvertTo-MountPath", StringComparison.Ordinal))
            .ShouldBeTrue(
                $"{BuildScript} translates its named cache volume as if it were a host path. "
                    + "`rendlio-recalc-shim-cargo` is a docker volume, not a directory on this "
                    + "machine.");
    }

    [Fact]
    public void The_mount_probe_asks_for_the_root_bundle_as_well_as_the_crate()
    {
        string[] lines = ScriptLines();

        bool expectsCrate = lines.Any(line =>
            line.Contains("$expected", StringComparison.Ordinal)
            && line.Contains(
                "/probe/native/rendlio-recalc-shim/Cargo.toml",
                StringComparison.Ordinal));

        // Self-check: the crate is what the probe was originally for, so if this has moved then the
        // bundle assertions below are being made about a probe that no longer exists.
        expectsCrate.ShouldBeTrue(
            $"{BuildScript}'s mount probe no longer expects the crate's Cargo.toml.");

        bool mountsBundle = lines.Any(line =>
            line.Contains("--volume", StringComparison.Ordinal)
            && line.Contains("$RootBundle", StringComparison.Ordinal)
            && line.Contains("/probe-roots.pem", StringComparison.Ordinal));

        bool expectsBundle = lines.Any(line =>
            line.Contains("$expected", StringComparison.Ordinal)
            && line.Contains("/probe-roots.pem", StringComparison.Ordinal));

        (mountsBundle && expectsBundle).ShouldBeTrue(
            $"{BuildScript}'s mount probe does not test the root bundle (mounted={mountsBundle}, "
                + $"expected={expectsBundle}). Probing the crate alone does not settle it: a FILE "
                + "bind mount whose host side the daemon cannot resolve is not refused — it comes "
                + "up as an empty DIRECTORY, the container's `[ -f /host-roots.pem ]` then skips "
                + "in silence, and the lane dies on the certificate error the mount existed to "
                + "prevent. TEMP and the checkout can sit on different drives.");
    }

    /// <summary>
    /// The probe's verdict. A form is taken only when all three answers are right — the sentinel
    /// came back, nothing reported itself missing, and the exit was zero — because an exit code on
    /// its own cannot tell a healthy mount from a probe that never ran. The argv truncation the
    /// script's own comment describes produces `sh -c 'echo '`, which exits 0 having verified
    /// nothing at all; accepting on the code alone would then mount an empty <c>/src</c>.
    /// </summary>
    [Fact]
    public void A_host_path_form_is_taken_only_on_the_sentinel_the_missing_list_and_the_exit_code()
    {
        string[] lines = ScriptLines();

        bool echoes = lines.Any(line =>
            line.Contains("$probeCommand", StringComparison.Ordinal)
            && line.Contains("'echo ' + $sentinel", StringComparison.Ordinal));

        bool readBack = lines.Any(line =>
            line.Contains("$ran =", StringComparison.Ordinal)
            && line.Contains("$sentinel", StringComparison.Ordinal));

        (echoes && readBack).ShouldBeTrue(
            $"{BuildScript}'s mount probe does not echo a sentinel and read it back "
                + $"(echoed={echoes}, read={readBack}). It is the only thing that separates a "
                + "container that ran and found everything from one that never ran.");

        int probeRun = Array.FindIndex(
            lines,
            line => line.Contains("& docker @mountProbe", StringComparison.Ordinal));
        int verdict = Array.FindIndex(
            lines,
            line => line.Contains("$code -eq 0", StringComparison.Ordinal));
        int accepts = Array.FindIndex(
            lines,
            line => line.Contains("$MountForm = $form", StringComparison.Ordinal));

        // Self-check: every assertion below is about the window between running the probe and
        // taking the form, so all three landmarks have to exist and be in that order.
        (probeRun >= 0 && verdict > probeRun && accepts > verdict).ShouldBeTrue(
            $"{BuildScript}'s mount probe no longer runs, decides and accepts in that order "
                + $"(run={probeRun}, decide={verdict}, accept={accepts}).");

        (accepts - verdict).ShouldBeLessThanOrEqualTo(
            2,
            $"{BuildScript} accepts a host-path form at line index {accepts}, which is no longer "
                + $"inside the guard at {verdict}.");

        (lines[verdict].Contains("$ran", StringComparison.Ordinal)
            && lines[verdict].Contains("$missing.Count -eq 0", StringComparison.Ordinal))
            .ShouldBeTrue(
                $"{BuildScript} takes a host-path form on the exit code alone: "
                    + lines[verdict].Trim()
                    + ". A truncated `sh -c` argument list — the parse the script's own comment "
                    + "is written about — exits 0 with no output, so this would accept a form "
                    + "whose probe verified nothing and then bind an empty `/src`.");

        lines.Skip(probeRun).Take(verdict - probeRun)
            .Any(line => line.Contains("if ($LASTEXITCODE)", StringComparison.Ordinal))
            .ShouldBeTrue(
                $"{BuildScript} drops docker's own exit code when the probe throws, so every "
                    + "terminating-error path reports the `$code = 1` it was initialised with. "
                    + "The code that actually fires on these boxes is 125, `invalid volume "
                    + "specification` — and a fabricated `exit 1` is the failure this change "
                    + "exists to stop printing.");
    }

    [Fact]
    public void The_container_trusts_the_host_roots_in_addition_to_its_own_and_before_it_downloads()
    {
        string[] lines = ScriptLines();

        int guard = Array.FindIndex(
            lines,
            line => line.Contains("[ -f /host-roots.pem ]", StringComparison.Ordinal));
        int append = Array.FindIndex(
            lines,
            line => line.Contains("cat /etc/ssl/certs/ca-certificates.crt", StringComparison.Ordinal));
        int sslCertFile = Array.FindIndex(
            lines,
            line => line.Contains("export SSL_CERT_FILE=", StringComparison.Ordinal));
        int curlCaBundle = Array.FindIndex(
            lines,
            line => line.Contains("export CURL_CA_BUNDLE=", StringComparison.Ordinal));
        int firstDownload = Array.FindIndex(
            lines,
            line => line.Contains("rustup ", StringComparison.Ordinal));

        (guard >= 0 && append >= 0 && sslCertFile >= 0 && curlCaBundle >= 0).ShouldBeTrue(
            $"{BuildScript} no longer teaches the container the host's roots (guard={guard}, "
                + $"append={append}, SSL_CERT_FILE={sslCertFile}, CURL_CA_BUNDLE={curlCaBundle}). "
                + "Both variables are needed: RE-1316 measured rustup honouring SSL_CERT_FILE in "
                + "this image despite being a rustls client, and cargo's fetch reading "
                + "CURL_CA_BUNDLE through OpenSSL.");

        // Self-check for the ordering assertion below, which is vacuous if nothing downloads.
        firstDownload.ShouldBeGreaterThan(-1);

        (append < firstDownload && sslCertFile < firstDownload && curlCaBundle < firstDownload)
            .ShouldBeTrue(
                $"{BuildScript} downloads before it trusts the host's roots (first rustup at "
                    + $"index {firstDownload}, exports at {sslCertFile} and {curlCaBundle}). The "
                    + "hook has to precede the first thing that reaches the network, or it "
                    + "protects nothing.");

        // The image's own bundle is concatenated FIRST, which is what makes this an addition rather
        // than a replacement. A container trusting ONLY the host's export would lose every root the
        // image ships, and would then fail on a box that intercepts nothing at all.
        lines[append].Contains("/host-roots.pem", StringComparison.Ordinal).ShouldBeTrue(
            $"{BuildScript} builds its CA bundle without the exported host roots.");

        lines[append].IndexOf("ca-certificates.crt", StringComparison.Ordinal)
            .ShouldBeLessThan(
                lines[append].IndexOf("/host-roots.pem", StringComparison.Ordinal),
                $"{BuildScript} REPLACES the image's trusted roots with the host's rather than "
                    + "appending to them. The container would then distrust every authority the "
                    + "image shipped — a wider change than the interception it answers.");
    }

    [Fact]
    public void Neither_rustup_line_discards_the_error_that_would_explain_a_failure()
    {
        string[] rustup =
        [
            .. ScriptLines().Where(line => line.Contains("rustup ", StringComparison.Ordinal)),
        ];

        // Self-check: `rustup component add` and `rustup target add`. A rename that took both out
        // of this scan would leave the assertions below sweeping nothing.
        rustup.Length.ShouldBeGreaterThanOrEqualTo(
            2,
            $"{BuildScript} runs {rustup.Length} rustup command(s); this guard expects the "
                + "component line and the target line.");

        string[] silenced = [.. rustup.Where(DiscardsStandardError)];

        (silenced.Length == 0).ShouldBeTrue(
            $"{BuildScript} sends a rustup command's errors to /dev/null: "
                + string.Join(" | ", silenced.Select(line => line.Trim()))
                + ". Under `set -e` that kills the container with no output at all, and the "
                + "script's own closing message — \"the container's own output above says "
                + "where\" — is then false by construction for exactly the commands whose output "
                + "it suppressed. RE-1316 is what that costs: a TLS-scanned box presented as a "
                + "bare `exit 1` and took a separate container to diagnose.");

        // A line may capture its output to a file instead of letting it through — that is how the
        // download progress stays quiet on success — but the failure path then has to hand the
        // capture back, or the silence is the same silence by another route.
        string[] capturedWithoutDump =
        [
            .. rustup.Where(line =>
                line.Contains("> /tmp/", StringComparison.Ordinal)
                && !(line.Contains("cat ", StringComparison.Ordinal)
                    && line.Contains(">&2", StringComparison.Ordinal))),
        ];

        (capturedWithoutDump.Length == 0).ShouldBeTrue(
            $"{BuildScript} captures a rustup command's output to a file and never prints it: "
                + string.Join(" | ", capturedWithoutDump.Select(line => line.Trim()))
                + ". A capture nobody reads on failure is `> /dev/null` spelled differently.");
    }

    /// <summary>
    /// Whether a shell line routes its standard error to <c>/dev/null</c>, in either spelling that
    /// does it: <c>2&gt;/dev/null</c> directly, or <c>2&gt;&amp;1</c> after stdout has already been
    /// discarded there.
    /// </summary>
    private static bool DiscardsStandardError(string line)
    {
        if (line.Contains("2>/dev/null", StringComparison.Ordinal)
            || line.Contains("2> /dev/null", StringComparison.Ordinal))
        {
            return true;
        }

        int discard = line.IndexOf("/dev/null", StringComparison.Ordinal);
        return discard >= 0 && line.IndexOf("2>&1", StringComparison.Ordinal) > discard;
    }

    /// <summary>The script's executable lines, comments removed.</summary>
    private static string[] ScriptLines() =>
    [
        .. CodeOnly(File.ReadAllText(
                Path.Combine(RepoPaths.Root, BuildScript.Replace('/', Path.DirectorySeparatorChar))))
            .Split('\n'),
    ];

    /// <summary>
    /// Drops PowerShell block comments and whole-line comments — which, inside the script's
    /// here-string, are the container shell's comments and go by the same rule.
    /// <c>Rendlio.Cli.Tests.PlatformSensitivityGateTests</c> reads the gate scripts this way for
    /// the same reason.
    /// </summary>
    private static string CodeOnly(string script)
    {
        List<string> code = [];
        bool inBlock = false;

        foreach (string line in script.Split('\n'))
        {
            string trimmed = line.Trim();

            if (inBlock)
            {
                inBlock = !trimmed.EndsWith("#>", StringComparison.Ordinal);
                continue;
            }

            if (trimmed.StartsWith("<#", StringComparison.Ordinal))
            {
                inBlock = !trimmed.EndsWith("#>", StringComparison.Ordinal);
                continue;
            }

            if (!trimmed.StartsWith('#'))
            {
                code.Add(line);
            }
        }

        return string.Join('\n', code);
    }
}
