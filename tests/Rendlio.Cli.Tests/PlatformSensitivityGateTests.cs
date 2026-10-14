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
    /// The scopes the gate publishes, which are the three solutions CI builds. Same three, and
    /// that is the point: a scope the gate cannot resolve is an invocation line in two contributor docs
    /// that fails only for whoever types it next.
    /// </summary>
    private static readonly string[] GateScopes =
        ["rendlio.sln", "apps/apps.sln", "apps/licence-service/Rendlio.Commerce.sln"];

    [Fact]
    public void No_workflow_runs_on_a_windows_or_macos_runner()
    {
        // The premise. If a Windows leg ever appears in CI, the gate's whole rationale changes —
        // the divergence would be caught upstream and the checklist would be describing a hazard
        // that no longer exists. Failing here does not mean the leg is wrong; it means §6 has to
        // be re-read against the new topology.
        //
        // Only the hosted-runner half is assertable. `corpus-nightly` runs on
        // `[self-hosted, corpus]`, and no label in the YAML says what that box runs, so its OS is
        // documented in §6 rather than pinned here — the same line Fs12Open4Tests draws around
        // throughput.
        string[] workflows =
        [
            .. Directory.EnumerateFiles(
                Path.Combine(RepoRoot(), Workflows.Replace('/', Path.DirectorySeparatorChar))),
        ];

        // Self-check: a renamed workflow directory would make the loop below iterate nothing.
        Assert.NotEmpty(workflows);

        List<string> declarations = [];
        List<string> offenders = [];

        foreach (string workflow in workflows)
        {
            foreach (string line in File.ReadAllLines(workflow))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith('#') || !trimmed.StartsWith("runs-on:", StringComparison.Ordinal))
                {
                    continue;
                }

                string declaration = $"{Path.GetFileName(workflow)}: {trimmed}";
                declarations.Add(declaration);

                if (trimmed.Contains("windows", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Contains("macos", StringComparison.OrdinalIgnoreCase))
                {
                    offenders.Add(declaration);
                }
            }
        }

        // Self-check: a renamed key would make the assertion below vacuously true.
        Assert.NotEmpty(declarations);

        Assert.True(
            offenders.Count == 0,
            "A workflow now runs on a Windows or macOS runner: "
                + string.Join("; ", offenders)
                + $". {DevelopmentDoc} §6 and {GateScript} are both premised on CI being Linux-only, so "
                + "that premise needs re-reading rather than this assertion needs relaxing.");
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
