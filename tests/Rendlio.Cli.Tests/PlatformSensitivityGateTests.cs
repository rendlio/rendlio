using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The platform-sensitivity gate (<c>docs/DEVELOPMENT.md</c> §6, <c>tools/linux-gate</c>) exists
/// because of an asymmetry in this project's plumbing rather than anything in its code: every
/// workflow in <c>.github/workflows/</c> runs on Linux, every gate in the local loop runs on
/// Windows, and merges are fast-forward pushes — so CI's Linux verdict lands only after
/// <c>main</c> has moved, and a change that is green on Windows and red on Ubuntu is invisible to
/// every pre-merge gate the project has. That is how a refusal branch keyed on
/// <c>Uri.TryCreate("/a/t.png", UriKind.Absolute)</c> — <see langword="true"/> on Unix, where a
/// rooted POSIX path parses as an implicit <c>file:</c> URI, and <see langword="false"/> on
/// Windows — rode three consecutive pushes to <c>main</c> before <c>b156759c</c>.
/// <para>
/// The gate is a checklist plus a script, which is to say it is prose plus a file: nothing in the
/// build would notice either half being dropped, or the premise underneath both of them changing.
/// So it is pinned the way this repo pins its other prose contracts —
/// <see cref="Fs00EnvNamespaceTests"/> for FS-00 §2, <see cref="FamilyContractSpineTests"/> for
/// FS-00 §14. The checklist's <em>wording</em> is deliberately not asserted; a copy-edit has to
/// pass. What is asserted is that the premise still holds and that the rule, the invocation and
/// the scopes it names still point at things that exist.
/// </para>
/// </summary>
public sealed class PlatformSensitivityGateTests
{
    private const string GateScript = "tools/linux-gate/linux-gate.ps1";
    private const string ContainerScript = "tools/linux-gate/run-inside.sh";
    private const string DevelopmentDoc = "docs/DEVELOPMENT.md";
    private const string ContributingGuide = "CONTRIBUTING.md";
    private const string Workflows = ".github/workflows";

    /// <summary>
    /// The repo-root file both halves of the gate look for to prove the checkout really is mounted
    /// at <c>/src</c> — see <see cref="Both_halves_of_the_gate_prove_the_checkout_actually_mounted"/>
    /// for why a bind mount that docker accepted is not yet a bind mount that carries anything.
    /// </summary>
    private const string MountMarker = "global.json";

    /// <summary>
    /// How long the <see cref="Translate"/> harness may take before it is a hang rather than a slow
    /// box. Same name and same ceiling as <c>FuzzProcessContractTests</c>, which spawns a child from
    /// this same test tree; the call it bounds costs well under a second on both platforms.
    /// </summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>
    /// The pwsh harness <see cref="Translate"/> writes to a temp file and runs: it locates
    /// <c>ConvertTo-MountPath</c> in the gate script through PowerShell's own parser, dot-sources
    /// that one function, and prints a <c>form TAB host-path TAB mounted-path</c> line for every
    /// pair of a ValidateSet form and a path to translate. Reading the forms off the parameter
    /// rather than naming them here is what lets
    /// <see cref="Every_host_path_form_the_gate_probes_is_one_the_wsl_daemon_can_find"/> hold a
    /// form the script grows tomorrow to the same rule as the two it has today.
    /// </summary>
    private const string MountPathHarness = """
        $ErrorActionPreference = 'Stop'

        $gate = <GATE-SCRIPT>
        $hostPaths = @(<HOST-PATHS>)

        $parseErrors = $null
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($gate, [ref] $null, [ref] $parseErrors)
        if ($parseErrors) { throw "the gate script does not parse: $($parseErrors[0])" }

        $definition = $ast.Find({
                param($node)
                $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
                    $node.Name -eq 'ConvertTo-MountPath'
            }, $true)
        if (-not $definition) { throw 'ConvertTo-MountPath is not defined in the gate script.' }

        . ([scriptblock]::Create($definition.Extent.Text))

        $forms = @(
            (Get-Command ConvertTo-MountPath).Parameters['Form'].Attributes |
                Where-Object { $_ -is [System.Management.Automation.ValidateSetAttribute] } |
                ForEach-Object { $_.ValidValues })
        if (-not $forms) { throw 'ConvertTo-MountPath''s -Form parameter declares no ValidateSet.' }

        foreach ($form in $forms) {
            # Not $host, which is PowerShell's automatic host-UI object.
            foreach ($hostPath in $hostPaths) {
                "$form`t$hostPath`t" + (ConvertTo-MountPath -Path $hostPath -Form $form)
            }
        }
        """;

    /// <summary>
    /// The harness behind §6 row 8. It parses each script a workflow runs with PowerShell's own
    /// parser and prints, per command invocation, every argument that would be glob-expanded on
    /// Unix: one whose source text carries a wildcard and is not a quoted string.
    /// <para>
    /// It reports a <c>COMMANDS</c> line per script as well, so the caller can tell "no invocation
    /// carries an unquoted wildcard" from "no invocation was looked at" — a parser that matched
    /// nothing would otherwise read as a clean sweep.
    /// </para>
    /// </summary>
    private const string WildcardArgumentHarness = """
        $ErrorActionPreference = 'Stop'

        foreach ($script in @(<SCRIPTS>)) {
            $parseErrors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile($script, [ref] $null, [ref] $parseErrors)
            if ($parseErrors) { throw "$script does not parse: $($parseErrors[0])" }

            $invocations = @($ast.FindAll({
                    param($node)
                    $node -is [System.Management.Automation.Language.CommandAst]
                }, $true))

            "COMMANDS`t$script`t$($invocations.Count)"

            foreach ($invocation in $invocations) {
                foreach ($element in $invocation.CommandElements) {
                    # A script block is a VALUE handed to a cmdlet, never a string an argument
                    # binder globs, and its text is the one element here that spans lines.
                    if ($element -is [System.Management.Automation.Language.ScriptBlockExpressionAst]) { continue }

                    # `*` and `?` only. `[` is a wildcard to the globber too, but in PowerShell
                    # SOURCE it opens a type literal, an indexer and an attribute far more often
                    # than a character class — scanning for it reports `[System.IO.Path]` and
                    # `[Guid]` and buries the finding it exists to surface.
                    $text = $element.Extent.Text
                    if ($text -notmatch '[*?]') { continue }

                    # A quoted argument is passed through verbatim on both platforms. Everything
                    # else — a bare word, a variable, a parenthesised expression — is a candidate
                    # for expansion, and the expansion happens on the VALUE, so `(Join-Path $b '*')`
                    # is caught here even though its wildcard is quoted inside the expression.
                    $first = $text.Substring(0, 1)
                    if ($first -eq '"' -or $first -eq "'") { continue }

                    $flattened = $text -replace '\s+', ' '
                    "WILDCARD`t$script`t$($element.Extent.StartLineNumber)`t$flattened"
                }
            }
        }
        """;

    /// <summary>
    /// Every solution <c>tools/linux-gate/linux-gate.ps1</c> offers as a named scope.
    /// </summary>
    /// <remarks>
    /// <para><c>native/native.sln</c> is the fourth lane (RE-1153 phase 2a-ii, CONTRIBUTING.md
    /// "Build &amp; test"): the suite that P/Invokes the shipped recalc shim, outside
    /// <c>rendlio.sln</c> because it FAILS rather than skips without a library a container Rust
    /// build produces.</para>
    /// <para>The row lands with the solution file and never before it, and
    /// <c>linux-gate.ps1</c>'s own <c>$Targets</c> map says so from the other side. The check below
    /// asserts every scope named here <em>resolves to a file that exists</em>, and it runs inside
    /// <c>rendlio.sln</c> — on RE-1153's own mandatory gate and on every other change's — so a
    /// scope declared ahead of its solution would redden the whole tree. That is the point of
    /// naming them at all: a scope the gate cannot resolve is an invocation line in two contributor docs
    /// that fails only for whoever types it next.</para>
    /// </remarks>
    private static readonly string[] GateScopes =
    [
        "rendlio.sln",
        "apps/apps.sln",
        "apps/licence-service/Rendlio.Commerce.sln",
        "native/native.sln",
    ];

    /// <summary>
    /// The configurations a gate scope's solution is asked for, both of which are asked for by
    /// something that then reads the output tree: CI builds <c>-c Release</c>
    /// (<c>build.yml</c>'s <c>native-lane</c>, <c>apps-ci.yml</c>'s two lanes, and
    /// <c>linux-gate.ps1</c>, whose <c>-Configuration</c> defaults to it) and the local loop
    /// builds the SDK default, Debug (CONTRIBUTING.md's <c>dotnet build rendlio.sln</c> and
    /// <c>dotnet test native/native.sln</c>).
    /// </summary>
    private static readonly string[] BuiltConfigurations = ["Debug", "Release"];

    /// <summary>The §6 subsection that carries the container-engine outage and its regime limit.</summary>
    private const string EngineHeading = "When the container engine goes away";

    /// <summary>The shared diagnostic that subsection sends a reader to.</summary>
    private const string EngineSource = "apps/testing/ContainerEngine.cs";

    /// <summary>
    /// Every suite <see cref="EngineSource"/> claims to be compiled into. All five Lane B test
    /// projects, which is the claim the file itself makes and the reason it is not a project.
    /// </summary>
    private static readonly string[] EngineConsumers =
    [
        "apps/converter-worker/tests/Rendlio.Playground.Worker.Tests/Rendlio.Playground.Worker.Tests.csproj",
        "apps/licence-service/tests/Rendlio.Commerce.Tests/Rendlio.Commerce.Tests.csproj",
        "apps/playground-api/jobs/playground-cleanup/tests/Rendlio.Playground.Cleanup.Tests/"
            + "Rendlio.Playground.Cleanup.Tests.csproj",
        "apps/playground-api/tests/Rendlio.Playground.Api.Tests/Rendlio.Playground.Api.Tests.csproj",
        "apps/playground-email/tests/Rendlio.Playground.Email.Tests/Rendlio.Playground.Email.Tests.csproj",
    ];

    /// <summary>
    /// The jobs allowed to run somewhere other than Linux, and the argument for each — which is
    /// what keeps this an exception rather than a relaxation.
    /// </summary>
    /// <remarks>
    /// <para><c>release.yml</c>'s <c>native-shim</c> matrix builds the recalc shim's <c>cdylib</c>
    /// for each shipping RID on that RID's own operating system, because ADR-019 §Cross-RID build
    /// measured <c>x86_64-pc-windows-msvc</c> and <c>aarch64-apple-darwin</c> failing to LINK from
    /// Ubuntu for want of a linker, and refused the two alternatives (a GNU-ABI <c>.dll</c>, and
    /// <c>osxcross</c> redistributing the Apple SDK).</para>
    /// <para><strong>It does not relax §6</strong>, and the reason is what the leg does rather than
    /// where it runs: those jobs run <c>cargo</c> over <c>native/</c> and nothing else. No .NET
    /// builds there, no test in <c>rendlio.sln</c> executes there, and <c>apps/**</c> is untouched
    /// — so no managed code gets a Windows verdict out of CI, which is the asymmetry §6 exists for.
    /// They also run only on a version tag, where <c>main</c> has long since moved.</para>
    /// </remarks>
    private static readonly (string Workflow, string Job)[] NonLinuxLegs =
    [
        ("release.yml", "native-shim"),
    ];

    [Fact]
    public void No_workflow_runs_on_a_windows_or_macos_runner()
    {
        // The premise. If a Windows leg ever appears in CI, the gate's whole rationale changes —
        // the divergence would be caught upstream and the checklist would be describing a hazard
        // that no longer exists. Failing here does not mean the leg is wrong; it means §6 has to
        // be re-read against the new topology, and `NonLinuxLegs` is where the re-reading is
        // recorded once it has happened.
        //
        // Only the hosted-runner half is assertable. `corpus-nightly` runs on
        // `[self-hosted, corpus]`, and no label in the YAML says what that box runs, so its OS is
        // documented in §6 rather than pinned here — the same line Fs12Open4Tests draws around
        // throughput.
        //
        // EVERY `runs-on:` IS RESOLVED TO LITERALS, and one that cannot be resolved fails. Reading
        // the `runs-on:` line alone was this assertion's shape until RE-1182, and it is blind
        // exactly where it matters: `runs-on: ${{ matrix.os }}` puts the operating system in
        // `strategy.matrix`, which a line-at-a-time scan never reads, so a Windows leg added that
        // way passed this test 10/10 with the leg in place. An expression this method cannot
        // resolve is therefore a failure rather than a skip — the evasion has to be loud the first
        // time, not the second.
        string[] workflows =
        [
            .. Directory.EnumerateFiles(
                Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar))),
        ];

        // Self-check: a renamed workflow directory would make the loop below iterate nothing.
        Assert.NotEmpty(workflows);

        List<string> declarations = [];
        List<string> offenders = [];
        List<string> unresolved = [];
        List<string> expected = [.. NonLinuxLegs.Select(leg => $"{leg.Workflow}: {leg.Job}")];
        List<string> exercised = [];

        foreach (string workflow in workflows)
        {
            string file = Path.GetFileName(workflow);

            foreach ((string job, string[] body) in Jobs(File.ReadAllLines(workflow)))
            {
                foreach (string declared in RunsOnValues(body))
                {
                    string[] runners = Resolve(declared, body);
                    string where = $"{file}: {job}: runs-on: {declared}";

                    if (runners.Length == 0)
                    {
                        unresolved.Add(where);
                        continue;
                    }

                    foreach (string runner in runners)
                    {
                        declarations.Add($"{where} -> {runner}");

                        if (!runner.Contains("windows", StringComparison.OrdinalIgnoreCase)
                            && !runner.Contains("macos", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string leg = $"{file}: {job}";

                        if (expected.Contains(leg))
                        {
                            exercised.Add(leg);
                        }
                        else
                        {
                            offenders.Add($"{where} -> {runner}");
                        }
                    }
                }
            }
        }

        // Self-check: a renamed key would make the assertion below vacuously true.
        Assert.NotEmpty(declarations);

        Assert.True(
            unresolved.Count == 0,
            "A `runs-on:` does not resolve to a literal runner label: "
                + string.Join("; ", unresolved)
                + ". This assertion resolves `${{ matrix.<key> }}` through the job's own "
                + "`strategy.matrix` and takes anything else as unreadable, because an unreadable "
                + "declaration is how a Windows leg last entered CI unnoticed. Teach it the new "
                + "form rather than dropping the job.");

        Assert.True(
            offenders.Count == 0,
            "A workflow now runs on a Windows or macOS runner: "
                + string.Join("; ", offenders)
                + $". {DevelopmentDoc} §6 and {GateScript} are both premised on CI being Linux-only for "
                + "everything that builds or tests managed code, so that premise needs re-reading "
                + "— and if the leg is right, recording in `NonLinuxLegs` with the argument for it "
                + "— rather than this assertion needing relaxing.");

        // The allow-list is held to being live, the same way every other census here is: a row
        // that stops matching any job is a row describing a topology this repository no longer has,
        // and it would go on excusing a job that came back under the same name.
        Assert.Equal(expected.Order(StringComparer.Ordinal), exercised.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_gate_the_agent_docs_publish_exists_and_every_scope_it_names_resolves()
    {
        string root = RepoRoot();

        foreach (string half in new[] { GateScript, ContainerScript })
        {
            Assert.True(
                File.Exists(Path.Combine(root, half.Replace('/', Path.DirectorySeparatorChar))),
                $"{half} is missing, but {ContributingGuide} and {DevelopmentDoc} §6 both tell a contributor to run it.");
        }

        string script = File.ReadAllText(
            Path.Combine(root, GateScript.Replace('/', Path.DirectorySeparatorChar)));

        foreach (string scope in GateScopes)
        {
            Assert.True(
                File.Exists(Path.Combine(root, scope.Replace('/', Path.DirectorySeparatorChar))),
                $"{GateScript} offers '{scope}' as a scope, but no such solution exists.");

            Assert.Contains(scope, script, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The other direction of the same pin: every solution the script offers as a named scope is
    /// one <see cref="GateScopes"/> declares.
    /// </summary>
    /// <remarks>
    /// <para>The assertion above starts from <see cref="GateScopes"/> and walks to the script, so
    /// on its own it is one-directional — a lane added to <c>$Targets</c> alone is named by the
    /// gate, typed by contributors, documented in two contributor docs, and pinned by nothing. That is not a
    /// hypothetical shape: <c>native</c> sat in the map as a dormant row through the whole of
    /// RE-1153 phase 2a-i, deliberately, because its counterpart here could not land until the
    /// solution file existed — and nothing would have noticed if the counterpart had never
    /// followed.</para>
    /// <para>What it buys is small and exact: the file-exists check the assertion above makes is
    /// what a wrong path in the map costs today, and it only runs for scopes this array names. A
    /// fifth lane that arrives with a typo'd path reddens here rather than on the machine of
    /// whoever types the invocation next.</para>
    /// </remarks>
    [Fact]
    public void Every_scope_the_gate_script_offers_is_one_the_checklist_declares()
    {
        string script = File.ReadAllText(
            Path.Combine(RepoRoot(), GateScript.Replace('/', Path.DirectorySeparatorChar)));

        Match map = Regex.Match(script, @"\$Targets\s*=\s*@\{(?<body>[^}]*)\}");

        Assert.True(
            map.Success,
            $"{GateScript} no longer declares its scopes as a `$Targets = @{{ … }}` hash table, so "
                + "this census cannot read them. Teach it the new shape rather than dropping it — "
                + "an unreadable declaration is the failure mode this test exists to prevent.");

        string[] offered =
        [
            .. Regex.Matches(map.Groups["body"].Value, @"^\s*[A-Za-z0-9_]+\s*=\s*'(?<path>[^']+)'\s*$", RegexOptions.Multiline)
                .Select(entry => entry.Groups["path"].Value),
        ];

        // Self-check, in this file's own idiom: a reader that matched nothing would make the
        // comparison below assert that `GateScopes` is empty, which it is not, and a reader that
        // matched nothing on a script whose rows had merely been reformatted would say so here
        // rather than three lines down in a diff of two empty lists.
        Assert.NotEmpty(offered);

        Assert.Equal(
            GateScopes.Order(StringComparer.Ordinal),
            offered.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Every project a gate scope's solution BUILDS is one that solution LISTS, and every row of
    /// its configuration table selects the configuration that row answers for, at <c>Any CPU</c> —
    /// together, what makes <c>-c Release</c> mean Release for all of it and
    /// <c>bin/&lt;Configuration&gt;/</c> one tree.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured, RE-1184.</b> MSBuild resolves a project reference's configuration out of
    /// the SOLUTION's configuration table, and a reference to a project the solution does not list
    /// is not in that table: <c>ShouldUnsetParentConfigurationAndPlatform</c> defaults to true for
    /// a solution build, so such a project is built with <c>Configuration</c> and <c>Platform</c>
    /// UNSET and falls back to its own default — <c>Debug</c> — whatever was asked for.
    /// <c>native/native.sln</c> listed only its test project, so
    /// <c>dotnet build native/native.sln -c Release</c> wrote <c>src/Rendlio.Recalc/bin/Debug/</c>
    /// and copied THAT assembly into the Release test output. Three gates said Release and meant
    /// Debug: build.yml's <c>native-lane</c> job, this gate's own <c>native</c> scope, and the
    /// lane's records. For the one suite in the tree that exists to exercise a P/Invoke boundary
    /// that is precisely the build where its failure class — lifetime around a <c>SafeHandle</c>,
    /// a pinned buffer, inlining — shows up and nowhere else.</para>
    /// <para><b>The same invariant <c>tools/linux-gate/run-inside.sh</c> states from the other
    /// side</b>: the output tree is pinned to <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>
    /// (CONTRIBUTING.md, FS-00 §5), so a build that asks for one configuration and writes another leaves
    /// every later <c>--no-build</c> reporting a verdict for assemblies it did not build.</para>
    /// <para><b>Both sides of the <c>=</c>, measured RE-1184 round 5.</b> The first form of this
    /// test asserted that the KEY <c>{guid}.Release|Any CPU.Build.0</c> was present and never what
    /// it mapped TO — and a row reading <c>{guid}.Release|Any CPU.Build.0 = Debug|Any CPU</c>
    /// satisfied it while being the defect above in full, because the right-hand side is what the
    /// solution actually builds. Measured by hand on <c>native/native.sln</c>: with
    /// <c>Rendlio.Recalc</c>'s two Release right-hand sides flipped to Debug and the keys left
    /// alone, the key assertion passed and <c>dotnet build native/native.sln -c Release</c> wrote
    /// <c>src/Rendlio.Recalc/bin/Debug/</c> again. So the right-hand side is what this reads, and
    /// for <c>Debug</c> as well as <c>Release</c> — see <see cref="BuiltConfigurations"/> for who
    /// asks for each.</para>
    /// <para><b>The platform half is the same row.</b> Every mapping lands on <c>Any CPU</c>, and
    /// that is how a solution build hands MSBuild <c>Platform=AnyCPU</c> as a genuine global
    /// property — which is what beats a shell that exports <c>Platform=x64</c> and keeps the
    /// <c>x64</c>/<c>x86</c> solution configurations safe to keep
    /// (<c>Directory.Build.props</c> §"Output paths", FS-00 §5). It is asserted here for the same
    /// reason the configuration half is: <c>RepoBuildConfigurationTests</c>'s
    /// <c>Every_solution_platform_maps_onto_any_cpu</c> states it for <c>rendlio.sln</c> alone, so
    /// the other three gate scopes — <c>native/native.sln</c>, which this change adds, among
    /// them — had it pinned nowhere.</para>
    /// <para><b>One-directional, deliberately.</b> A member nothing references costs a compile; a
    /// reference no member covers costs a configuration. Only the second is a defect, and equality
    /// would forbid a solution from carrying a project for any other reason —
    /// <c>native/native.sln</c> carries <c>Rendlio.Analyzers</c> for exactly one, since
    /// <c>src/Directory.Build.props</c> attaches it to every project beneath <c>src/</c> through an
    /// item this text census cannot see.</para>
    /// <para>Text over committed text: no MSBuild evaluation, so it runs in milliseconds on the
    /// verdict every change already takes, and it covers all four scopes rather than the one that
    /// was wrong. The other three were self-contained when this landed and stay so by it.</para>
    /// </remarks>
    [Fact]
    public void Every_project_a_gate_scope_builds_is_one_its_solution_lists()
    {
        string root = RepoRoot();

        foreach (string scope in GateScopes)
        {
            string solution = Path.Combine(root, scope.Replace('/', Path.DirectorySeparatorChar));
            string text = File.ReadAllText(solution);

            // Non-empty is asserted inside the reader, and it has to be: the closure walk below
            // starts from what it returned, so a reader that matched nothing would satisfy every
            // assertion here vacuously.
            Dictionary<string, string> listed = ListedProjects(solution, text, scope);
            List<(string Guid, string Configuration, string Platform, string Entry,
                string TargetConfiguration, string TargetPlatform)> mappings =
                    ProjectConfigurations(text, scope);

            // GUID to project, so a bad row below names a file rather than a GUID. Built with an
            // assertion rather than ToDictionary because two projects sharing one GUID is itself
            // the failure — one row would then answer for both, and the loser is whichever MSBuild
            // resolves second.
            Dictionary<string, string> named = new(StringComparer.OrdinalIgnoreCase);

            foreach ((string project, string guid) in listed)
            {
                string relative = Path.GetRelativePath(root, project);

                Assert.True(File.Exists(project), $"{scope} lists '{relative}', which is not there.");

                Assert.True(
                    named.TryAdd(guid, relative),
                    $"{scope} gives '{relative}' the same project GUID as '{named.GetValueOrDefault(guid)}', "
                        + "so one configuration-table row answers for both projects.");

                foreach (string configuration in BuiltConfigurations)
                {
                    // A listed project with no mapping is not built by the solution at all, which
                    // puts any reference to it back on the unset path this test is about. Both
                    // configurations, because both are asked for by something that then reads the
                    // output tree — see BuiltConfigurations.
                    Assert.True(
                        mappings.Any(mapping =>
                            mapping.Guid == guid
                            && mapping.Configuration == configuration
                            && mapping.Platform == "Any CPU"
                            && mapping.Entry == "Build.0"),
                        $"{scope} lists '{relative}' and maps no '{configuration}|Any CPU.Build.0' "
                            + $"for it, so `-c {configuration}` does not build it through this "
                            + "solution at all and every reference to it resolves with "
                            + "Configuration UNSET.");
                }
            }

            // And what those rows map TO, which is what MSBuild reads and what the key alone never
            // said. Every row of the table, not just the two above: `ActiveCfg` as well as
            // `Build.0`, and the x64/x86 solution configurations `Directory.Build.props` keeps so
            // that a solution build in a `Platform=x64` shell resolves instead of failing MSB4126
            // — which are safe to keep only while they all land on `Any CPU`.
            foreach ((string guid, string configuration, string platform, string entry,
                string targetConfiguration, string targetPlatform) in mappings)
            {
                string subject = named.TryGetValue(guid, out string? project) ? project : guid;
                string row = $"{configuration}|{platform}.{entry}";

                Assert.True(
                    targetConfiguration == configuration,
                    $"{scope} answers '{row}' for '{subject}' with "
                        + $"'{targetConfiguration}|{targetPlatform}'. The right-hand side of a "
                        + "configuration row is what the solution builds, so that build writes "
                        + $"bin/{targetConfiguration}/ while everything downstream — the workflow "
                        + "that asked, this gate's scope, every later --no-build step — reads "
                        + $"bin/{configuration}/ and reports a verdict for assemblies it did not "
                        + "build (FS-00 §5).");

                Assert.True(
                    targetPlatform == "Any CPU",
                    $"{scope} answers '{row}' for '{subject}' with platform '{targetPlatform}'. "
                        + "Every mapping in this repo lands on `Any CPU`, which is how a solution "
                        + "build hands MSBuild Platform=AnyCPU as a genuine global property and "
                        + "keeps one output tree; a row that selects anything else opens "
                        + "bin/<Platform>/<Configuration>/ beside it (Directory.Build.props, "
                        + "FS-00 §5).");
            }

            Queue<string> pending = new(listed.Keys);
            HashSet<string> walked = new(StringComparer.OrdinalIgnoreCase);

            while (pending.Count > 0)
            {
                string project = pending.Dequeue();
                if (!walked.Add(project))
                {
                    continue;
                }

                foreach (string referenced in ReferencedProjects(project, root))
                {
                    Assert.True(
                        listed.ContainsKey(referenced),
                        $"{scope} builds '{Path.GetRelativePath(root, referenced)}' — "
                            + $"'{Path.GetRelativePath(root, project)}' references it — and does "
                            + "not list it, so the solution's configuration table has no row for it "
                            + "and MSBuild builds it in its own default (Debug) whatever `-c` "
                            + "asked for. Add it and everything it references to the solution, or "
                            + "set ShouldUnsetParentConfigurationAndPlatform=false on the "
                            + "referencing project and teach this census why.");

                    pending.Enqueue(referenced);
                }
            }
        }
    }

    [Fact]
    public void Both_halves_of_the_gate_prove_the_checkout_actually_mounted()
    {
        string root = RepoRoot();

        // Comments stripped, and that is the shape of this test rather than a detail of it. Both
        // halves of the gate explain the mount at length — `linux-gate.ps1` carries the four
        // measured host-path forms as a comment table — so an assertion over the raw text is
        // satisfied by the prose *describing* the fix and stays green when the fix itself is gone.
        // Measured on the first version of this test: `/mnt/` had three occurrences in the script
        // and exactly one was code, so deleting the translation and the probe left it passing.
        string host = CodeOnly(File.ReadAllText(
            Path.Combine(root, GateScript.Replace('/', Path.DirectorySeparatorChar))));
        string container = CodeOnly(File.ReadAllText(
            Path.Combine(root, ContainerScript.Replace('/', Path.DirectorySeparatorChar))));

        // Self-checks, in the idiom this file already uses twice: a stripper that stopped stripping
        // would put every assertion below back to being satisfiable by prose, and one that stripped
        // everything would make them all vacuous the other way. Both of these strings live only in
        // comments; `ConvertTo-MountPath` occurs only in code.
        Assert.DoesNotContain(".SYNOPSIS", host, StringComparison.Ordinal);
        Assert.DoesNotContain("invalid volume specification", host, StringComparison.Ordinal);
        Assert.Contains("ConvertTo-MountPath", host, StringComparison.Ordinal);

        // `docker run --volume` hands the HOST half of the spec to the daemon, and the daemon here
        // is a WSL distribution with no `C:\` of its own: a drive-letter path is refused outright
        // (exit 125, before the container starts), which took the whole gate out on this box until
        // RE-567. So the host path is translated to WSL's automount root, and the form is PROBED
        // rather than inferred — because the failure mode next door is silent. An MSYS-style
        // `/c/Users/…` is a spec this daemon ACCEPTS and populates with nothing, so a gate that
        // guessed wrong would build an empty tree, and for a scope with nothing left to build that
        // reads as a pass. Neither half may take the mount on trust.
        Assert.True(
            host.Contains("/mnt/", StringComparison.Ordinal),
            $"{GateScript} no longer builds a WSL automount host path. If the translation moved to "
                + "another mechanism (`wslpath`, or a daemon that translates for itself) this "
                + "assertion needs re-reading against it rather than deleting; if it was simply "
                + "removed, the gate is back to exit 125 on a WSL daemon, which is RE-567.");

        // The load-bearing one: a marker that does not exist makes the host half reject every
        // candidate form and the container half fail every run — loudly, but for a reason with
        // nothing to do with the platform this gate is here to measure.
        Assert.True(
            File.Exists(Path.Combine(root, MountMarker)),
            $"Both halves of the gate prove the mount landed by looking for '{MountMarker}' at the "
                + "repo root, and there is no such file, so the gate cannot run at all.");

        Assert.Contains(MountMarker, host, StringComparison.Ordinal);
        Assert.Contains($"/src/{MountMarker}", container, StringComparison.Ordinal);
    }

    /// <summary>
    /// The translation RUN, not read. Every other assertion in this file is over text, which is
    /// the right shape for a prose contract and the wrong one for arithmetic: <c>/mnt/c/…</c> and
    /// <c>/mnt/C/…</c> are the same substring search and only one of them is a path WSL's
    /// automount root has. So this dot-sources <c>ConvertTo-MountPath</c> out of the real script —
    /// through PowerShell's own parser, so a rename fails here rather than silently matching
    /// nothing — and checks what it returns against a table written out by hand. Derived
    /// expectations would agree with any bug the two derivations share.
    /// </summary>
    [Fact]
    public void Every_host_path_form_the_gate_probes_is_one_the_wsl_daemon_can_find()
    {
        // A checkout as the gate sees it, the same path already forward-slashed, a second drive
        // (whose letter must come back lowercased — `/mnt/D` is not what WSL automounts), the
        // exported root bundle, which is a FILE and the second of the two host paths RE-567 is
        // about, and a path with spaces, since TEMP and the checkout can both carry them.
        (string Host, string DriveLetter, string WslAutomount)[] cases =
        [
            (@"C:\Users\dev\source\repos\rendlio",
                "C:/Users/dev/source/repos/rendlio",
                "/mnt/c/Users/dev/source/repos/rendlio"),
            ("C:/Users/dev/source/repos/rendlio",
                "C:/Users/dev/source/repos/rendlio",
                "/mnt/c/Users/dev/source/repos/rendlio"),
            (@"D:\a\b",
                "D:/a/b",
                "/mnt/d/a/b"),
            (@"C:\Users\dev\AppData\Local\Temp\rendlio-linux-gate-host-roots.pem",
                "C:/Users/dev/AppData/Local/Temp/rendlio-linux-gate-host-roots.pem",
                "/mnt/c/Users/dev/AppData/Local/Temp/rendlio-linux-gate-host-roots.pem"),
            (@"C:\Program Files\one two\three",
                "C:/Program Files/one two/three",
                "/mnt/c/Program Files/one two/three"),
        ];

        List<(string Form, string Host, string Mounted)> translated =
            Translate([.. cases.Select(entry => entry.Host)]);

        // Self-check: an empty ValidateSet, or a harness that found the function and called it for
        // nothing, would leave every assertion below iterating over no rows at all.
        Assert.NotEmpty(translated);

        // The silent one, asserted over EVERY form the script is willing to be handed rather than
        // over the two it names today. An MSYS-style `/c/Users/…` is a spec this box's daemon
        // ACCEPTS and populates with nothing, so a form that produced it would not fail: it would
        // mount an empty tree, and for a scope with nothing left to build that reads as a pass.
        string[] msys =
        [
            .. translated
                .Where(row => row.Mounted.Length > 2
                    && row.Mounted[0] == '/'
                    && char.IsLetter(row.Mounted[1])
                    && row.Mounted[2] == '/')
                .Select(row => $"{row.Form}: '{row.Host}' -> '{row.Mounted}'"),
        ];

        Assert.True(
            msys.Length == 0,
            $"{GateScript} builds an MSYS-style single-letter host path: "
                + string.Join("; ", msys)
                + ". That form is not rejected by a WSL daemon — it is accepted and bind-mounts "
                + "nothing, so the gate would build an empty tree and report a verdict about no "
                + "code at all. RE-567 measured it; it must never be a candidate form.");

        foreach ((string host, string driveLetter, string wslAutomount) in cases)
        {
            AssertMountPath(translated, "drive-letter", host, driveLetter);
            AssertMountPath(translated, "wsl-automount", host, wslAutomount);
        }
    }

    /// <summary>
    /// Both host paths, and the marker before either is read. The checkout is the obvious one; the
    /// exported root bundle is the one a fix reaches for second, and without <c>/host-roots.pem</c>
    /// the container's restore dies <c>NU1900</c> against nuget.org on a TLS-intercepted box —
    /// which reads as a dependency problem and is a trust-store one.
    /// </summary>
    [Fact]
    public void Both_host_paths_the_gate_mounts_are_translated_and_the_marker_is_read_first()
    {
        string root = RepoRoot();
        string[] host =
        [
            .. CodeOnly(File.ReadAllText(
                Path.Combine(root, GateScript.Replace('/', Path.DirectorySeparatorChar)))).Split('\n'),
        ];

        string[] volumes = [.. host.Where(line => line.Contains("--volume", StringComparison.Ordinal))];

        // Self-check: a script that no longer builds any `--volume` argument this way would make
        // the scan below pass over nothing.
        Assert.NotEmpty(volumes);

        List<string> untranslated = [];
        List<string> mounted = [];

        foreach (string line in volumes)
        {
            foreach (string variable in new[] { "$RepoRoot", "$RootBundle" })
            {
                if (!line.Contains(variable, StringComparison.Ordinal))
                {
                    continue;
                }

                mounted.Add(variable);
                if (!line.Contains("ConvertTo-MountPath", StringComparison.Ordinal))
                {
                    untranslated.Add($"{variable}: {line.Trim()}");
                }
            }
        }

        Assert.True(
            untranslated.Count == 0,
            $"{GateScript} hands a host path to `docker run --volume` without translating it: "
                + string.Join(" | ", untranslated)
                + ". A drive-letter path is refused outright by a WSL daemon (exit 125, before the "
                + "container starts), which is RE-567 and took every scope of this gate out.");

        foreach (string variable in new[] { "$RepoRoot", "$RootBundle" })
        {
            Assert.True(
                mounted.Contains(variable),
                $"No `--volume` line in {GateScript} mounts {variable} any more. Both host paths "
                    + "need the translation, not just the checkout: the exported root bundle is "
                    + "how the container gets this box's trusted roots, and a bundle whose host "
                    + "side the daemon cannot find comes up as a DIRECTORY, which run-inside.sh's "
                    + "`[ -f /host-roots.pem ]` then skips in silence.");
        }

        // The named package-cache volume is the negative control: `rendlio-linux-gate-nuget` is a
        // docker volume rather than a path on this host, so translating it would be wrong. If the
        // scan above ever starts matching it, the scan has stopped discriminating.
        Assert.DoesNotContain(
            volumes,
            line => line.Contains(":/nuget", StringComparison.Ordinal)
                && line.Contains("ConvertTo-MountPath", StringComparison.Ordinal));

        string[] container =
        [
            .. CodeOnly(File.ReadAllText(
                Path.Combine(root, ContainerScript.Replace('/', Path.DirectorySeparatorChar)))).Split('\n'),
        ];

        int marker = LineIndexOf(container, $"/src/{MountMarker}");
        int copy = LineIndexOf(container, "tar -C /src");
        int restore = LineIndexOf(container, "dotnet restore");

        Assert.True(
            marker >= 0,
            $"{ContainerScript} no longer checks for /src/{MountMarker}, so a hand-rolled "
                + "`docker run` against it can build an empty tree and call the result a platform "
                + "verdict.");

        foreach ((string what, int where) in new[] { ("the copy to /work", copy), ("the restore", restore) })
        {
            Assert.True(
                where > marker,
                $"{ContainerScript} reaches {what} at line {where} but only proves the mount landed "
                    + $"at line {marker}. The marker check has to come first, or the failure the "
                    + "reader sees is a missing solution rather than a missing mount.");
        }
    }

    /// <summary>
    /// <c>CONTRIBUTING.md</c>'s two-command rule, on the leg that is furthest from anyone able to re-run
    /// it by hand. The rule is explicit that the classifier runs <em>even when</em>
    /// <c>dotnet test</c> exited non-zero — "that is when it has the most to say, because it names
    /// the assembly that aborted or went missing" — and a <c>set -e</c> script that leaves the
    /// test run unguarded honours it only on the path where it is redundant.
    /// <para>
    /// RE-1104: two engine-scope runs in one turn hit the VSTest host stop
    /// (<c>tools/test-gate/README.md</c> §"Why a host stops"), and both ended
    /// <c>linux-gate: FAIL (1)</c> under the divergence banner with no <c>test-gate</c> line
    /// anywhere in the log. <c>TRN003</c> — re-run once, whole — and a genuine Linux-only red are
    /// then the same two console lines, which is exactly the judgement this directory exists to
    /// let a contributor make.
    /// </para>
    /// </summary>
    [Fact]
    public void The_container_half_gates_the_run_even_when_the_tests_went_red()
    {
        string root = RepoRoot();

        // Comments stripped for the reason the mount fact gives: this script explains the rule it
        // implements at length, so an assertion over the raw text is satisfied by the paragraph
        // ABOUT the sequencing and stays green when the sequencing itself is gone.
        string code = CodeOnly(File.ReadAllText(
            Path.Combine(root, ContainerScript.Replace('/', Path.DirectorySeparatorChar))));
        string[] lines = code.Split('\n');

        // Self-check, in this file's idiom: a stripper that stopped stripping would put every
        // assertion below back to being satisfiable by prose. Both of these live only in comments.
        Assert.DoesNotContain("Why a host stops", code, StringComparison.Ordinal);
        Assert.DoesNotContain("CONTRIBUTING.md", code, StringComparison.Ordinal);

        // The premise. Without `set -e` an unguarded `dotnet test` would fall through on its own
        // and everything below is a rule about a hazard that is not there — so if this ever goes,
        // it is this test that needs re-reading rather than the script that needs a guard.
        Assert.Contains("set -e", code, StringComparison.Ordinal);

        int tested = LineIndexOf(lines, "dotnet test ");
        int gated = LineIndexOf(lines, "tools/test-gate");

        Assert.True(
            tested >= 0 && gated >= 0,
            $"{ContainerScript} no longer runs both halves of the two-command rule: `dotnet test` "
                + $"at line {tested}, `tools/test-gate` at line {gated} (-1 is absent). The engine "
                + "scope's whole claim is that the rule holds inside the container as much as "
                + "outside it.");

        Assert.True(
            gated > tested,
            $"{ContainerScript} reaches `tools/test-gate` at line {gated}, before `dotnet test` at "
                + $"line {tested}. The classifier reads the TRX set the test run writes; ahead of "
                + "it there is nothing to read and every declared assembly is missing.");

        // The guard itself. `dotnet test` may not be a bare simple command: under `set -e` that is
        // an abort, and the abort lands on precisely the run whose verdict nobody can otherwise
        // read. `build.yml` spells the same thing `continue-on-error` + `if: always()`.
        Match capture = Regex.Match(
            lines[tested],
            @"\|\|\s*(?<variable>[A-Za-z_][A-Za-z0-9_]*)=\$\?");

        Assert.True(
            capture.Success,
            $"{ContainerScript} line {tested} runs `dotnet test` without capturing its exit code: "
                + $"'{lines[tested].Trim()}'. Under `set -e` a failing test run aborts the script "
                + "there and the `tools/test-gate` check below never runs — which is backwards, "
                + "because a red run is when the classifier has the most to say. If the capture "
                + "moved to another shape (an `if !`, a trap), re-read this assertion against it "
                + "rather than deleting it. RE-1104.");

        // …and the captured code is still what the script exits with, after the gate. A guard that
        // swallowed the failure would satisfy the assertion above and turn every red engine leg
        // green, which is worse than the abort it replaced.
        string variable = capture.Groups["variable"].Value;
        int exited = LineIndexOf(lines, $"exit \"${variable}\"");

        Assert.True(
            exited > gated,
            $"{ContainerScript} captures `dotnet test`'s exit code into ${variable} and then does "
                + $"not `exit \"${variable}\"` after the gate (found at line {exited}, gate at "
                + $"{gated}). Holding the code is only half of it: unexited, the guard swallows "
                + "every red test run and the container leg reports a pass for it.");

        // The gate's own failure still fails the run, so a clean `dotnet test` cannot carry a
        // TRN003 out of the container as a pass. `|| exit $?` and not `|| exit`, which `|| exit 0`
        // satisfies while swallowing the finding — the same failure mode the assertion above
        // reasons about for the other half.
        Assert.Contains(
            "|| exit $?",
            lines[gated],
            StringComparison.Ordinal);

        // And the gate's own CONDITION is the scope, and only the scope. Everything above pins the
        // mechanism the original defect used — `set -e` plus an unguarded simple command — and the
        // whole of it can be satisfied while the gate is skipped on red anyway, by widening this
        // `if` to `[ "$engine" = '1' ] && [ "$tests" -eq 0 ]`. That is not a hypothetical shape: it
        // is "don't bother gating a run that already failed", which is the exact instinct RE-1104
        // exists to correct, and it reintroduces the defect in full.
        int guarded = Array.FindLastIndex(
            lines,
            gated,
            line => line.TrimStart().StartsWith("if ", StringComparison.Ordinal));

        Assert.True(
            guarded >= 0,
            $"{ContainerScript} reaches `tools/test-gate` at line {gated} with no `if` above it, so "
                + "the scope guard this test reads is not there to read. The check is the engine "
                + "scope's alone — spec/test-assemblies.json declares the engine's assemblies, so "
                + "every other scope is TRN007 by construction. Re-read this against whatever "
                + "replaced the guard rather than deleting it.");

        string guard = lines[guarded].Trim();

        Assert.True(
            guard.Contains("$engine", StringComparison.Ordinal)
                && !guard.Contains(variable, StringComparison.Ordinal),
            $"{ContainerScript} line {guarded} guards the `tools/test-gate` check with '{guard}'. "
                + $"That condition has to be the scope and only the scope: naming ${variable} in it "
                + "skips the classifier on exactly the run it is there for, which is RE-1104 with "
                + "the sequencing above it still correct. If the scope test moved to another name, "
                + "re-read this assertion against it.");

        // …and NOTHING BETWEEN the two halves consults it either. The assertion above reads the
        // NEAREST `if` above the check, and the same instinct satisfies that by nesting rather
        // than by widening:
        //
        //     if [ "$tests" -eq 0 ]; then
        //         if [ "$engine" = '1' ]; then
        //
        // — where the nearest `if` is the scope test, names no exit code, and the gate is skipped
        // on red all the same. Measured rather than imagined: that shape leaves every row of this
        // class green, and driven against a stub `dotnet` it makes `run-inside.sh` behave exactly
        // as `fa192e8be` did — engine scope, red tests, the classifier reached zero times. So the
        // rule this pins is the interval and not a shape: between the test run and the classifier,
        // nothing may depend on how the tests went. A line that merely REPORTS the code trips this
        // too; re-read it against that rather than deleting it.
        int consulted = Array.FindIndex(
            lines,
            tested + 1,
            gated - tested,
            line => line.Contains(variable, StringComparison.Ordinal));

        string offender = consulted < 0 ? string.Empty : lines[consulted].Trim();

        Assert.True(
            consulted < 0,
            $"{ContainerScript} names ${variable} at line {consulted}, between `dotnet test` at "
                + $"{tested} and the `tools/test-gate` check at {gated}: '{offender}'. Whatever "
                + "branches on it there skips the classifier on the red path — RE-1104 whole, with "
                + "the capture, the ordering and the scope guard above it all still correct.");

        // And ${variable} is ASSIGNED before the run, because `set -u` is the other half of the
        // `set -e` this fact opens on. `|| tests=$?` assigns only when the tests FAIL, so without
        // an initialiser the `exit` below is an unbound-variable abort on precisely the runs that
        // passed. Measured against the same stub: the green engine cell exits 1, with the
        // classifier's own "none aborted, none short" printed above it — `linux-gate: FAIL` and
        // its divergence banner over a tree that diverged in nothing, which is the wrong bounce
        // RE-1104 exists to stop, arriving from the other side.
        int initialised = Array.FindIndex(
            lines,
            0,
            tested,
            line => Regex.IsMatch(line, $@"^\s*{Regex.Escape(variable)}="));

        Assert.True(
            initialised >= 0,
            $"{ContainerScript} captures `dotnet test`'s exit code into ${variable} at line "
                + $"{tested} and never assigns ${variable} ahead of it. Under `set -u` that is an "
                + "abort at the `exit` below on every run whose tests all PASSED, reported as a "
                + "Linux divergence by a gate whose own classifier just said there was none. If "
                + "the initialiser moved to another shape (a `declare`, a default expansion), "
                + "re-read this assertion against it.");
    }

    [Fact]
    public void Both_agent_docs_carry_the_trigger_rule_and_point_at_the_gate()
    {
        string root = RepoRoot();

        foreach (string doc in new[] { ContributingGuide, DevelopmentDoc })
        {
            string text = File.ReadAllText(
                Path.Combine(root, doc.Replace('/', Path.DirectorySeparatorChar)));

            // The invocation, so a renamed script cannot leave a dangling command behind, and the
            // trigger, which is the half that makes the leg run at all: a script nobody is told to
            // reach for is a script nobody reaches for.
            Assert.Contains(GateScript, text, StringComparison.Ordinal);
            Assert.Contains("apps/**", text, StringComparison.Ordinal);
        }

        // The checklist lives in one place and the short guide points at it, rather than the two
        // drifting apart.
        Assert.Contains(
            DevelopmentDoc,
            File.ReadAllText(Path.Combine(root, ContributingGuide)),
            StringComparison.Ordinal);

        string checklist = File.ReadAllText(
            Path.Combine(root, DevelopmentDoc.Replace('/', Path.DirectorySeparatorChar)));

        // The API the incident turned on, and the commit that closed it. A checklist that has lost
        // the case it was written for is a checklist nobody will trust the rest of.
        Assert.Contains("Uri.TryCreate", checklist, StringComparison.Ordinal);
        Assert.Contains("b156759c", checklist, StringComparison.Ordinal);
    }

    /// <summary>
    /// §6 row 8, enforced rather than described. Every <c>.ps1</c> a workflow runs is parsed with
    /// PowerShell's own parser, and no command in it may be handed an argument that Unix would
    /// glob-expand: one whose source text carries <c>*</c> or <c>?</c> and is not a quoted string.
    /// <para>
    /// This is the one row of the checklist whose remedy is <b>not</b> <c>linux-gate.ps1</c> — that
    /// leg builds and tests a solution inside the container and never invokes a script in
    /// <c>tools/</c>, so nothing in the local loop observes these files running on Linux at all.
    /// RE-690 is why the row exists: <c>&amp; java -cp (Join-Path $binaries '*')</c> is one
    /// argument on Windows and one-per-jar on Unix, where the second jar lands in the main-class
    /// position — so <c>verapdf-gate.ps1</c> was green under every local gate and exited 2 on
    /// every CI run, which would have taken <c>build</c> red on <c>main</c> and not only on its
    /// own branch.
    /// </para>
    /// <para>
    /// The rule is deliberately wider than native commands, though only those expand: a cmdlet's
    /// wildcard costs two quote characters to spell unambiguously, and an argument's binding is
    /// not decidable from the text — <c>&amp; $tool</c> and <c>Get-ChildItem</c> read alike here.
    /// What it cannot see is a wildcard that only exists at runtime (<c>&amp; java -cp $classpath</c>
    /// where the variable was built with one), which is exactly why the fix binds AND quotes; and
    /// <c>[</c>, which globs too but which PowerShell source spends on type literals and indexers,
    /// so scanning for it reports <c>[System.IO.Path]</c> and buries the finding.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_script_a_workflow_runs_quotes_every_wildcard_it_hands_a_command()
    {
        string root = RepoRoot();
        IReadOnlyList<string> scripts = ScriptsWorkflowsRun();

        // Self-check: this sweep's whole scope is the scripts that run on `ubuntu-latest`, and a
        // discovery that found none would make everything below vacuous rather than clean.
        Assert.NotEmpty(scripts);

        foreach (string script in scripts)
        {
            Assert.True(
                File.Exists(Path.Combine(root, script.Replace('/', Path.DirectorySeparatorChar))),
                $"A workflow in {Workflows} runs '{script}', but no such file exists.");
        }

        string[] lines = RunPwsh(
            WildcardArgumentHarness.Replace(
                "<SCRIPTS>",
                string.Join(
                    ", ",
                    scripts.Select(script =>
                        Literal(Path.Combine(root, script.Replace('/', Path.DirectorySeparatorChar))))),
                StringComparison.Ordinal),
            "workflow-script-wildcards",
            $"Parsing the {Workflows} scripts for unquoted wildcards").Split('\n');

        List<string> offenders = [];
        int commands = 0;

        foreach (string line in lines)
        {
            string[] fields = line.Trim('\r').Split('\t');

            if (fields.Length == 3 && fields[0] == "COMMANDS")
            {
                commands += int.Parse(fields[2], CultureInfo.InvariantCulture);
            }
            else if (fields.Length == 4 && fields[0] == "WILDCARD")
            {
                offenders.Add($"{fields[1]}:{fields[2]} — {fields[3]}");
            }
        }

        // Self-check: no command found is not a clean sweep, it is a sweep that did not happen.
        Assert.True(
            commands > 0,
            $"The parser found no command at all across {scripts.Count} script(s): "
                + string.Join(", ", scripts)
                + ". A script that genuinely stopped invoking anything would leave this sweep with "
                + "nothing to watch, so re-read what these scripts became rather than relaxing "
                + "this.");

        Assert.True(
            offenders.Count == 0,
            "A script a workflow runs hands a command an argument Unix would glob-expand: "
                + string.Join("; ", offenders)
                + $". Every workflow in {Workflows} runs on ubuntu-latest and every gate in the "
                + "local loop runs on Windows, where that argument is passed through untouched — "
                + "so this is green here and broken there, on the one class of file "
                + $"{GateScript} cannot check for you ({DevelopmentDoc} §6 row 8). Bind it and quote it: "
                + "`$classpath = Join-Path $bin '*'` then `-cp \"$classpath\"`.");
    }

    [Fact]
    public void The_container_engine_subsection_survives_and_the_diagnostic_it_names_is_wired_everywhere()
    {
        // The second half of the same asymmetry §6 is about, and it cost an hour before it was
        // written down: the container engine every apps/ storage row reaches its emulator through
        // stops under sustained load, and the loss arrives as three unrelated-looking failures. The
        // prose is a contract for the same reason the checklist above is — nothing in the build would
        // notice it being dropped — so the same three things are pinned: that it is still there, that
        // the recovery it publishes is still in it, and that everything it points at exists.
        string root = RepoRoot();
        string checklist = File.ReadAllText(
            Path.Combine(root, DevelopmentDoc.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Contains("### " + EngineHeading, checklist, StringComparison.Ordinal);

        // The recovery, which is the one line a reader needs at 2am and the one nobody could derive.
        Assert.Contains("rdctl shutdown", checklist, StringComparison.Ordinal);

        string source = Path.Combine(root, EngineSource.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(
            File.Exists(source),
            $"{EngineSource} is missing, but {DevelopmentDoc} §6 tells a reader that is what puts the"
                + " engine's own state on a failed storage row.");

        // Both directions, so the pointer cannot dangle either way: the diagnostic sends a reader to
        // that subsection by name, and a renamed heading has to fail here rather than in a message
        // nobody reads until something has already gone wrong.
        string diagnostic = File.ReadAllText(source);
        Assert.Contains(EngineHeading, diagnostic, StringComparison.Ordinal);
        Assert.Contains(DevelopmentDoc, diagnostic, StringComparison.Ordinal);

        // And the claim that makes it shared rather than copied. A lane that dropped the link would
        // still build, still pass, and quietly stop naming the engine on its own reds — which is the
        // whole failure this replaced, one suite at a time.
        foreach (string consumer in EngineConsumers)
        {
            string project = Path.Combine(root, consumer.Replace('/', Path.DirectorySeparatorChar));

            Assert.True(File.Exists(project), $"{consumer} does not exist.");

            // ROUND 1 [Low]: the Include and the file name on ONE line, not both somewhere in the
            // file. Every one of these csproj files also names ContainerEngine.cs in the comment
            // above the item, so a lane that dropped the <Compile Include> and kept the comment
            // satisfied a whole-file search — which is the exact regression this row is here for.
            Assert.True(
                File.ReadLines(project).Any(line =>
                    line.Contains("<Compile Include", StringComparison.Ordinal)
                    && line.Contains("ContainerEngine.cs", StringComparison.Ordinal)),
                $"{consumer} does not compile in {EngineSource}, so that lane no longer names the"
                    + " container engine on its own storage reds.");
        }
    }

    /// <summary>
    /// A run docker never started is not a divergence, and the gate may not say it is.
    /// <para>
    /// The banner below is the gate's whole claim, which is exactly why it has to be unreachable
    /// from a run that measured nothing. RE-569 was every scope of this gate exiting 125 on
    /// <c>invalid volume specification</c> — the daemon refusing a <c>--volume</c> spec before a
    /// container existed — with "a failure here that Windows does not reproduce is the divergence
    /// this gate exists to find" printed underneath it. A contributor who believes that line reports a
    /// divergence that is not there; the likelier reading is the worse one, that the tool is merely
    /// broken and the diff can be handed on with no Linux verdict at all, which is the hole
    /// <c>b156759c</c> was opened by and this gate was built to close.
    /// </para>
    /// <para>
    /// Asserted as text, because the gate is a PowerShell script this suite cannot execute — the
    /// same line every other test in this file draws. What that buys is the ORDERING, which is the
    /// structural half of the contract: the codes are classified inside the verdict block and ahead
    /// of the banner, so the banner is what is left in the trailing <c>else</c>. The behaviour
    /// itself is measured in <c>tools/linux-gate/README.md</c> §2.
    /// </para>
    /// <para>
    /// Ordering alone does not deliver the contract, which was measured rather than reasoned: with
    /// the banner's trailing <c>else</c> rewritten as a second <c>if ($exit -ne 0)</c> — valid
    /// PowerShell, the classification still ahead of the banner — exit 125 prints
    /// <c>DID NOT RUN</c> and then the divergence banner underneath it, which is RE-569 back with
    /// its own fix still in the file. So the chain's single head is pinned alongside the ordering:
    /// reaching the did-not-start branch has to mean NOT reaching the banner.
    /// </para>
    /// <para>
    /// Two more assertions are here because a mutation walked around the first version of its
    /// neighbour, and both cells live in the matrix rather than in this prose. The set is read out of
    /// its assignment AND counted, because <c>IndexOf</c> takes the first occurrence and an example
    /// of the set written into the comment block above the branch supplies one. And the banner's
    /// branch is pinned to open on an <c>else</c>, because the chain-head count reads column 0: the
    /// same second <c>if</c> indented four spaces left the count at 1 while the script printed both
    /// verdicts on 125.
    /// </para>
    /// </summary>
    [Fact]
    public void A_run_docker_never_started_is_not_reported_as_a_divergence()
    {
        const string Banner = "is the divergence this gate exists to find";
        const string Captured = "$exit = $LASTEXITCODE";

        string script = File.ReadAllText(
            Path.Combine(RepoRoot(), GateScript.Replace('/', Path.DirectorySeparatorChar)));

        // Self-check and anti-duplication pin in one: everything below is about ONE banner, so a
        // reworded banner makes the lot vacuous, and a second copy is a second path to a divergence
        // claim that this test would not be guarding.
        int banners = script.Split(Banner).Length - 1;
        Assert.True(
            banners == 1,
            $"Expected exactly one divergence banner in {GateScript}, found {banners}. Each one is a "
                + "path that can claim a platform divergence, and this test guards the window ahead "
                + "of the first.");

        int captured = script.IndexOf(Captured, StringComparison.Ordinal);
        Assert.True(
            captured >= 0,
            $"{GateScript} no longer captures the container's exit code as '{Captured}', which is "
                + "where this test anchors the verdict block. Re-read the block rather than the anchor.");

        // The verdict block: everything between capturing the container's exit code and the banner.
        string verdict = script[captured..script.IndexOf(Banner, StringComparison.Ordinal)];

        // The set is READ OUT of its assignment rather than searched for in the window, because
        // searching cannot fail here: the window explains all three codes in the comment block above
        // the branch and prints them again in the guidance the branch itself writes. Measured both
        // ways on this file — with the set narrowed to `@(125)`, which is 126 and 127 handed straight
        // back to the banner, a Contains for "126" over the window stays green, and stays green with
        // the comment lines stripped out as well, because "126/127" is inside a Write-Host.
        const string SetOpens = "$DidNotStart = @(";
        int members = verdict.IndexOf(SetOpens, StringComparison.Ordinal);
        Assert.True(
            members >= 0,
            $"{GateScript} no longer declares the did-not-start codes as '{SetOpens}...)' inside the "
                + "verdict block. That set is this test's subject: re-read it, not the anchor.");

        // And exactly one of them, for the reason the banner count above gives: `IndexOf` takes the
        // FIRST occurrence in the window, and the comment block that explains these three codes sits
        // exactly where an illustrative `$DidNotStart = @(125, 126, 127)` would be written next.
        // Measured on this file — that line added to the comment, the real set narrowed to `@(125)`
        // — and every other assertion here stays green, because the comment's copy is the one read.
        int declarations = verdict.Split(SetOpens).Length - 1;
        Assert.True(
            declarations == 1,
            $"Expected exactly one '{SetOpens}...)' in the verdict block of {GateScript}, found "
                + $"{declarations}. This test reads the first, so a second — an example in the comment "
                + "block above the branch, say — stands in for the set the script actually uses.");

        members += SetOpens.Length;
        string[] codes = verdict[members..verdict.IndexOf(')', members)]
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        // The three codes docker reserves for "your command never ran": 125, the daemon refusing
        // `docker run` outright; 127, the container up and unable to FIND what it was handed, which
        // from here is an /src that mounted empty; 126, found and not invocable. None of the three is
        // a statement about Linux, so none of them may fall through to the banner.
        Assert.True(
            codes is ["125", "126", "127"],
            $"Expected the did-not-start set to be exactly 125, 126, 127 — found ["
                + $"{string.Join(", ", codes)}]. A code dropped from it goes back under the divergence "
                + "banner, which is the whole of RE-569; a code added to it buries a verdict the "
                + "container did reach, and needs its own case in the comment block above the set.");

        // And the branch tests that set, so it cannot be left behind as a declaration nothing reads
        // while the codes fall through to the banner regardless.
        Assert.Contains("$DidNotStart -contains $exit", verdict, StringComparison.Ordinal);

        Assert.Contains("DID NOT RUN", verdict, StringComparison.Ordinal);

        // And the branch EXCLUDES the banner rather than merely preceding it. Everything above pins
        // that the classification exists and comes first; none of it pins that entering it means the
        // banner is not also entered. Measured on this file: with the banner's trailing `else`
        // rewritten as a second `if ($exit -ne 0)` — three characters, zero parse errors, every
        // assertion above still green — driving the committed block at $exit = 125 prints
        // `DID NOT RUN (125)` and then `FAIL (125)` with the divergence banner under it, which is
        // the whole of RE-569 with its own fix sitting in the file above. One verdict per run means
        // one chain, and one chain has exactly one head: a second statement-level `if` here is a
        // second block the same exit code can fall into.
        string[] verdictLines = script[captured..].Split('\n');
        int chainHeads = verdictLines.Count(line =>
            line.StartsWith("if ", StringComparison.Ordinal)
            || line.StartsWith("if(", StringComparison.Ordinal));
        Assert.True(
            chainHeads == 1,
            $"Expected exactly one statement-level `if` after '{Captured}' in {GateScript}, found "
                + $"{chainHeads}. PASS / DID NOT RUN / FAIL are one if/elseif/else chain so that a run "
                + "docker never started cannot also print the divergence banner; a second chain lets "
                + "both fire on one exit code.");

        // That count reads column 0, which is the shape this file has and not the shape the contract
        // needs: indent the same second `if ($exit -ne 0) {` by four spaces and the count stays at 1
        // while the script still prints both verdicts on 125. Measured, on this file. So the banner's
        // branch is pinned from the other end as well — the last block opened before the FAIL line
        // has to be an `else`, which is what "the branch that is LEFT when the other two miss" looks
        // like in text and what a second chain's `if (...)` cannot be. Deliberately whitespace- and
        // newline-agnostic: the keyword carries the meaning, the layout does not. Untrimming this to
        // `line.TrimStart().StartsWith("if ")` instead was measured first and reds the BASELINE —
        // `if (-not $Probe) {` inside the else block is a legitimate nested `if`.
        const string FailVerdict = "linux-gate: FAIL";
        int fails = script.Split(FailVerdict).Length - 1;
        Assert.True(
            fails == 1,
            $"Expected exactly one '{FailVerdict}' in {GateScript}, found {fails}. This test reads the "
                + "first as the banner branch's opener; a second is a second way to reach a divergence "
                + "claim.");

        int fail = script.IndexOf(FailVerdict, StringComparison.Ordinal);
        Assert.True(
            fail > captured,
            $"'{FailVerdict}' now precedes '{Captured}' in {GateScript}, so there is no verdict block "
                + "between them left to read. Re-read the block rather than the anchor.");

        string beforeFail = script[captured..fail];
        int opener = beforeFail.LastIndexOf('{');
        Assert.True(
            opener > 0,
            $"No block opens between '{Captured}' and '{FailVerdict}' in {GateScript}, so the verdict "
                + "chain this test reads is not there to read. Re-read the block, not the anchor.");

        string opensOn = beforeFail[..opener].TrimEnd();

        // The last LINE of it, for the message only: a fixed-width tail straddles the newline above
        // and prints the previous Write-Host's ending instead of the opener being complained about.
        string openerLine = opensOn[(opensOn.LastIndexOf('\n') + 1)..].Trim();
        Assert.True(
            opensOn.EndsWith("else", StringComparison.Ordinal),
            $"The block that prints '{FailVerdict}' in {GateScript} opens on "
                + $"'{openerLine} {{', not on an `else`. PASS / "
                + "DID NOT RUN / FAIL are one if/elseif/else chain, and the banner has to be the branch "
                + "LEFT when the other two do not match — otherwise one exit code prints two verdicts, "
                + "which is RE-569 with its own fix sitting in the file above it.");

        // And the run still fails. A verdict of "nothing was measured" that exited 0 would read as
        // a pass to every caller that checks the code rather than the wording — the one way this
        // change could be worse than the banner it replaces.
        Assert.Contains("exit $exit", script, StringComparison.Ordinal);
    }

    /// <summary>
    /// Asserts <paramref name="form"/> translated <paramref name="host"/> to
    /// <paramref name="expected"/>, and that the gate still offers that form at all.
    /// </summary>
    private static void AssertMountPath(
        IReadOnlyList<(string Form, string Host, string Mounted)> translated,
        string form,
        string host,
        string expected)
    {
        (string Form, string Host, string Mounted)[] rows =
            [.. translated.Where(row => row.Form == form && row.Host == host)];

        Assert.True(
            rows.Length == 1,
            $"{GateScript} returned {rows.Length} translations of '{host}' as '{form}', not one. "
                + "The form is read off the ValidateSet on ConvertTo-MountPath's -Form parameter, "
                + $"so a renamed or dropped form arrives here. Forms offered: "
                + string.Join(", ", translated.Select(row => row.Form).Distinct()));

        Assert.True(
            string.Equals(rows[0].Mounted, expected, StringComparison.Ordinal),
            $"{GateScript} translates '{host}' as '{form}' to '{rows[0].Mounted}', not "
                + $"'{expected}'. The daemon on this box is a WSL distribution with no drive "
                + "letters of its own, so the host half of a `--volume` spec has to be a path it "
                + "actually has; the drive letter is lowercased because /mnt/C is not /mnt/c.");
    }

    /// <summary>
    /// Dot-sources <c>ConvertTo-MountPath</c> out of the gate script and calls it once per
    /// (ValidateSet form, host path) pair, returning what it answered. The function is located
    /// through PowerShell's own parser rather than by text, so it is the shipped definition that
    /// runs and a rename fails loudly instead of matching nothing; the script around it — which
    /// pulls an image and starts a container — never executes.
    /// </summary>
    private static List<(string Form, string Host, string Mounted)> Translate(string[] hostPaths)
    {
        string gate = Path.Combine(RepoRoot(), GateScript.Replace('/', Path.DirectorySeparatorChar));

        // Both values are baked in as single-quoted PowerShell literals rather than passed as
        // arguments: `pwsh -File` re-parses what follows the script name, and a checkout or a TEMP
        // with a space in it is exactly the case this test carries a row for.
        string stdout = RunPwsh(
            MountPathHarness
                .Replace("<GATE-SCRIPT>", Literal(gate), StringComparison.Ordinal)
                .Replace("<HOST-PATHS>", string.Join(", ", hostPaths.Select(Literal)), StringComparison.Ordinal),
            "linux-gate-mount-path",
            $"Reading ConvertTo-MountPath out of {GateScript}");

        List<(string Form, string Host, string Mounted)> translated = [];
        foreach (string line in stdout.Split('\n'))
        {
            string[] fields = line.Trim('\r').Split('\t');
            if (fields.Length == 3)
            {
                translated.Add((fields[0], fields[1], fields[2]));
            }
        }

        return translated;
    }

    /// <summary>
    /// Runs <paramref name="source"/> as a <c>pwsh -NoProfile -NonInteractive -File</c> child and
    /// returns its stdout. Shared by both facts that need PowerShell's own parser to read a script
    /// this repository ships: what is asserted has to be the shipped definition, and the only thing
    /// that reads PowerShell exactly is PowerShell.
    /// </summary>
    /// <param name="source">The harness, with its placeholders already filled in.</param>
    /// <param name="namePrefix">Names the temp file, so a wedged child is identifiable.</param>
    /// <param name="what">What the child is doing, for the two failure messages.</param>
    /// <returns>Everything the child wrote to stdout.</returns>
    private static string RunPwsh(string source, string namePrefix, string what)
    {
        string harness = Path.Combine(
            Path.GetTempPath(),
            $"{namePrefix}-{Guid.NewGuid():N}.ps1");

        File.WriteAllText(harness, source);

        try
        {
            var startInfo = new ProcessStartInfo("pwsh")
            {
                WorkingDirectory = RepoRoot(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(harness);

            Process process;
            try
            {
                process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Could not start 'pwsh'.");
            }
            catch (Win32Exception exception)
            {
                throw new InvalidOperationException(
                    $"pwsh is not on PATH, so {what} cannot be done here — and neither can the "
                        + $"gate be run: {GateScript} opens `#Requires -Version 7`. Install "
                        + "PowerShell 7 rather than deleting this test.",
                    exception);
            }

            using (process)
            {
                // Both pipes go to a reader BEFORE the wait, and the wait is bounded. Draining them
                // in turn — ReadToEnd() on stdout, then on stderr, then an unbounded WaitForExit() —
                // is the redirect-deadlock shape: a child that fills the stderr pipe while this
                // thread sits inside stdout's ReadToEnd never exits, so stdout never closes and
                // neither read returns. Ten short lines is not a plausible way to fill a pipe, so
                // what is removed here is the shape and not a measured hang; the reason it is worth
                // removing anyway is the failure it would produce. A child that hangs hangs the TEST
                // HOST, and a stopped host is TRN003/004/005 — a whole-solution re-run that carries
                // no verdict at all (CONTRIBUTING.md, tools/test-gate/README.md §"Why a host stops").
                // Bounded, the same wedge is one red row that names this test and the pwsh it could
                // not finish.
                Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
                Task<string> errDrain = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(PatienceMilliseconds))
                {
                    process.Kill(entireProcessTree: true);
                    Assert.Fail(
                        $"pwsh — {what} — did not exit within "
                            + PatienceMilliseconds.ToString(CultureInfo.InvariantCulture)
                            + " ms and was killed. It costs well under a second on both platforms "
                            + "this suite runs on, so the ceiling is a diagnosis and not a "
                            + "measurement of anything.");
                }

                string stdout = outDrain.GetAwaiter().GetResult();
                string stderr = errDrain.GetAwaiter().GetResult();

                Assert.True(
                    process.ExitCode == 0,
                    $"{what} failed (exit {process.ExitCode}).\n"
                        + $"stdout: {stdout}\nstderr: {stderr}");

                return stdout;
            }
        }
        finally
        {
            File.Delete(harness);
        }
    }

    /// <summary>
    /// Every <c>.ps1</c> a workflow hands to <c>pwsh</c>, discovered rather than listed — so a
    /// second gate script added tomorrow is swept by the act of being wired, which is the half a
    /// named list always loses. Repo-relative and forward-slashed, as the workflows spell them.
    /// </summary>
    /// <returns>The scripts, ordered and without duplicates.</returns>
    private static IReadOnlyList<string> ScriptsWorkflowsRun()
    {
        SortedSet<string> scripts = new(StringComparer.Ordinal);

        foreach (string workflow in Directory.EnumerateFiles(
            Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar))))
        {
            foreach (string line in File.ReadAllLines(workflow))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith('#') || !trimmed.Contains("pwsh", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (string token in trimmed.Split(
                    [' ', '\t'],
                    StringSplitOptions.RemoveEmptyEntries))
                {
                    string candidate = token.Trim('"', '\'');
                    if (candidate.EndsWith(".ps1", StringComparison.Ordinal))
                    {
                        scripts.Add(candidate);
                    }
                }
            }
        }

        return [.. scripts];
    }

    /// <summary><paramref name="value"/> as a single-quoted PowerShell string literal.</summary>
    private static string Literal(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>
    /// Every job in a workflow, as (id, body). A job id is a two-space-indented key under the
    /// top-level <c>jobs:</c>; the body runs to the next one.
    /// </summary>
    /// <remarks>
    /// Line-based, like everything else in this class, and enough for the shapes this repository
    /// writes: `jobs:` is at column 0 and every job body is indented past its own id. The point of
    /// splitting at all is that `runs-on:` has to be read against ITS OWN job's `strategy.matrix`
    /// and no other's — a workflow with two matrix jobs would otherwise resolve one through the
    /// other's values.
    /// </remarks>
    private static IEnumerable<(string Id, string[] Body)> Jobs(string[] lines)
    {
        int start = Array.FindIndex(lines, line => line.TrimEnd() == "jobs:");

        if (start < 0)
        {
            yield break;
        }

        string? id = null;
        List<string> body = [];

        for (int index = start + 1; index < lines.Length; index++)
        {
            string line = lines[index];
            Match header = Regex.Match(line, @"^  ([A-Za-z0-9_-]+):\s*$");

            if (header.Success)
            {
                if (id is not null)
                {
                    yield return (id, [.. body]);
                }

                id = header.Groups[1].Value;
                body = [];
                continue;
            }

            body.Add(line);
        }

        if (id is not null)
        {
            yield return (id, [.. body]);
        }
    }

    /// <summary>Every <c>runs-on:</c> value declared in one job body, as written.</summary>
    private static IEnumerable<string> RunsOnValues(string[] body)
    {
        foreach (string line in body)
        {
            string trimmed = line.TrimStart();

            if (trimmed.StartsWith('#') || !trimmed.StartsWith("runs-on:", StringComparison.Ordinal))
            {
                continue;
            }

            yield return trimmed["runs-on:".Length..].Trim();
        }
    }

    /// <summary>
    /// The runner labels a <c>runs-on:</c> value names: itself when it is a literal, and every
    /// value the job's <c>strategy.matrix</c> gives the key when it is <c>${{ matrix.key }}</c>.
    /// </summary>
    /// <returns>The labels, or an empty array when the value cannot be resolved at all.</returns>
    private static string[] Resolve(string declared, string[] body)
    {
        Match expression = Regex.Match(declared, @"^\$\{\{\s*matrix\.([A-Za-z0-9_-]+)\s*\}\}$");

        if (!expression.Success)
        {
            // A literal, either bare (`ubuntu-latest`) or a label list (`[self-hosted, corpus]`).
            // Anything else carrying `${{` is an expression this method does not read, and the
            // caller fails on the empty array rather than passing it.
            return declared.Contains("${{", StringComparison.Ordinal)
                ? []
                : [.. Labels(declared)];
        }

        return [.. MatrixValues(body, expression.Groups[1].Value)];
    }

    /// <summary>A YAML scalar or inline sequence, as the labels it names.</summary>
    private static IEnumerable<string> Labels(string value)
    {
        string trimmed = value.Trim();

        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            trimmed = trimmed[1..^1];
        }

        return trimmed
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(label => label.Trim('\'', '"'))
            .Where(label => label.Length > 0);
    }

    /// <summary>
    /// Every value a job's <c>strategy.matrix</c> gives one key — under <c>include:</c> entries,
    /// as an inline list, or as a block sequence.
    /// </summary>
    private static IEnumerable<string> MatrixValues(string[] body, string key)
    {
        int start = Array.FindIndex(body, line => line.TrimEnd().EndsWith("matrix:", StringComparison.Ordinal));

        if (start < 0)
        {
            yield break;
        }

        int indent = body[start].Length - body[start].TrimStart().Length;

        for (int index = start + 1; index < body.Length; index++)
        {
            string line = body[index];

            if (line.Trim().Length == 0)
            {
                continue;
            }

            int here = line.Length - line.TrimStart().Length;

            if (here <= indent)
            {
                // Out of the matrix block.
                yield break;
            }

            string trimmed = line.TrimStart().TrimStart('-', ' ');

            if (trimmed.StartsWith('#') || !trimmed.StartsWith(key + ":", StringComparison.Ordinal))
            {
                continue;
            }

            string value = trimmed[(key.Length + 1)..].Trim();

            if (value.Length > 0)
            {
                foreach (string label in Labels(value))
                {
                    yield return label;
                }

                continue;
            }

            // A block sequence under the key: `os:` on its own line, then `- ubuntu-latest`.
            for (int item = index + 1; item < body.Length; item++)
            {
                string entry = body[item].TrimStart();

                if (!entry.StartsWith("- ", StringComparison.Ordinal))
                {
                    break;
                }

                foreach (string label in Labels(entry[2..]))
                {
                    yield return label;
                }
            }
        }
    }

    /// <summary>
    /// The index of the first line of <paramref name="lines"/> containing
    /// <paramref name="needle"/>, or -1.
    /// </summary>
    private static int LineIndexOf(string[] lines, string needle)
    {
        for (int index = 0; index < lines.Length; index++)
        {
            if (lines[index].Contains(needle, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// <paramref name="script"/> with its comments removed: PowerShell's <c>&lt;# … #&gt;</c> block
    /// and every whole-line <c>#</c> comment, which covers both halves of the gate since a shell
    /// script has only the latter. Narrow on purpose — a trailing inline comment survives, and
    /// nothing asserted here needs it not to.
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

    /// <summary>Every project file a solution lists, keyed by full path and valued by its GUID.</summary>
    /// <param name="solution">The solution file's full path.</param>
    /// <param name="text">That file's text, read once by the caller.</param>
    /// <param name="scope">Its repo-relative name, for the failure message.</param>
    /// <returns>The listed projects.</returns>
    private static Dictionary<string, string> ListedProjects(string solution, string text, string scope)
    {
        Dictionary<string, string> listed = new(StringComparer.OrdinalIgnoreCase);
        string directory = Path.GetDirectoryName(solution)!;

        foreach (Match entry in Regex.Matches(
            text,
            """^Project\("\{[^}]+\}"\)\s*=\s*"[^"]*",\s*"(?<path>[^"]+)",\s*"(?<guid>\{[^}]+\})""",
            RegexOptions.Multiline))
        {
            string relative = entry.Groups["path"].Value;

            // A solution FOLDER is declared with the same syntax and carries its own name where a
            // project carries a path, so the extension is what separates the two.
            if (!relative.EndsWith("proj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Solution paths are Windows-flavoured wherever the solution was written, and this
            // census runs on both platforms.
            listed[Path.GetFullPath(Path.Combine(directory, relative.Replace('\\', Path.DirectorySeparatorChar)))] =
                entry.Groups["guid"].Value;
        }

        Assert.True(listed.Count > 0, $"{scope} lists no project at all, so this census read nothing.");

        return listed;
    }

    /// <summary>
    /// Every row of a solution's <c>ProjectConfigurationPlatforms</c> section, split across its
    /// <c>=</c>: whose it is, what it answers for, and what it selects.
    /// </summary>
    /// <param name="text">The solution file's text, read once by the caller.</param>
    /// <param name="scope">Its repo-relative name, for the failure message.</param>
    /// <returns>The rows, in document order.</returns>
    /// <remarks>
    /// Read from the whole file rather than from inside the section, because the shape is the
    /// section: a <c>NestedProjects</c> row is <c>{guid} = {guid}</c> and a
    /// <c>SolutionConfigurationPlatforms</c> row carries no GUID at all, so neither can match.
    /// The entry name is anchored to the three MSBuild writes, because a platform may contain a
    /// space (<c>Any CPU</c>) and a looser pattern would swallow the entry into it.
    /// </remarks>
    private static List<(string Guid, string Configuration, string Platform, string Entry,
        string TargetConfiguration, string TargetPlatform)> ProjectConfigurations(
            string text, string scope)
    {
        List<(string Guid, string Configuration, string Platform, string Entry,
            string TargetConfiguration, string TargetPlatform)> rows = [];

        foreach (Match row in Regex.Matches(
            text,
            """
            ^\s*(?<guid>\{[^}]+\})\.(?<configuration>[^|]+)\|(?<platform>.+?)\.(?<entry>ActiveCfg|Build\.0|Deploy\.0)\s*=\s*(?<target>[^|]+)\|(?<targetPlatform>.+?)\s*$
            """,
            RegexOptions.Multiline))
        {
            rows.Add((
                row.Groups["guid"].Value,
                row.Groups["configuration"].Value,
                row.Groups["platform"].Value,
                row.Groups["entry"].Value,
                row.Groups["target"].Value,
                row.Groups["targetPlatform"].Value));
        }

        // Self-check, for the same reason ListedProjects has one: a reader that matched nothing
        // would satisfy every assertion over these rows without reading a byte of the table.
        Assert.True(
            rows.Count > 0,
            $"{scope} has no project configuration rows at all, so this census read nothing.");

        return rows;
    }

    /// <summary>Every project one project references, as full paths.</summary>
    /// <param name="project">The referencing project's full path.</param>
    /// <param name="root">The repo root, for the failure message.</param>
    /// <returns>The referenced projects.</returns>
    private static List<string> ReferencedProjects(string project, string root)
    {
        List<string> referenced = [];
        string directory = Path.GetDirectoryName(project)!;

        foreach (Match reference in Regex.Matches(
            File.ReadAllText(project),
            """<ProjectReference\s[^>]*Include\s*=\s*"(?<path>[^"]+)"""))
        {
            string include = reference.Groups["path"].Value;

            // A census that silently skipped what it could not resolve would report every solution
            // self-contained the moment one reference grew a property.
            Assert.False(
                include.Contains("$(", StringComparison.Ordinal),
                $"'{Path.GetRelativePath(root, project)}' references '{include}', whose path is an "
                    + "MSBuild expression this census cannot resolve. Teach it the property rather "
                    + "than letting the reference go unchecked.");

            referenced.Add(Path.GetFullPath(
                Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar))));
        }

        return referenced;
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
