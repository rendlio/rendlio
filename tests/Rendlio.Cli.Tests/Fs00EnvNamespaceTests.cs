namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-00 §2 fixes the <c>RENDLIO_*</c> environment namespace as a family contract: one name means
/// one thing in every Rendlio engine binary, an unrecognised <c>RENDLIO_*</c> variable is ignored
/// rather than refused, and <c>RENDLIO_&lt;ENGINE&gt;_*</c> is the one sanctioned way for a single
/// engine to diverge. The rule is a paragraph of prose with nothing in this repo standing behind
/// it — the grid engine reads only the family names, and its readers pull known names one by one,
/// so no build, analyzer or fixture would notice the paragraph being softened or dropped.
/// <para>
/// It has to hold anyway, and earlier than most contracts do. Env-var names get written into
/// user CI files, Dockerfiles and k8s manifests and stay there for years, and the
/// ignore-unknown half has to ship <em>inside</em> the v1 binaries: a binary already running under
/// a perpetual-fallback licence cannot be taught later to tolerate a variable a sibling engine
/// introduces after it shipped. So the paragraph is pinned the way the repo pins its other prose
/// contracts — <c>Fs09FamilyScopeTests</c> for FS-09 §2.1, <see cref="FamilyContractSpineTests"/>
/// for FS-00 §14, <c>Fs15ClaimContractTests</c> for FS-15. The phrases the rule is made of are
/// asserted rather than the paragraph as a whole, so a copy-edit passes and a rewrite that drops
/// one of them does not.
/// </para>
/// <para>
/// Scope note, because the two are easy to conflate: this is about <em>unknown</em> names. A known
/// name carrying an unparseable value stays a usage error, exit 3 (FS-12 §5, FS-10 §7 precedence
/// flag &gt; env &gt; default), and nothing here weakens that.
/// </para>
/// </summary>
public sealed class Fs00EnvNamespaceTests
{
    private const string Fs00 = "docs/FS/FS-00-architecture.md";

    /// <summary>
    /// The phrases the rule is made of. Each is a separate thing an edit could quietly drop while
    /// leaving behind a paragraph that still reads like a policy: the family-scope claim itself,
    /// the ignore-unknown disposition, the override spelling, the limit on how far that override
    /// reaches, and the carve-out that keeps service-side ops flags out of the namespace's
    /// promises.
    /// </summary>
    private static readonly string[] LoadBearing =
    [
        "family-scoped",
        "ignored, never an error",
        "`RENDLIO_<ENGINE>_*`",
        "takes precedence over the family name in that engine only",
        "ops-internal and exempt",
    ];

    [Fact]
    public void Section_2_fixes_the_rendlio_env_namespace_as_family_scoped()
    {
        string section = SectionTwo();

        // The rule quantifies over `RENDLIO_*`; the table row is what says what `RENDLIO_` is.
        // Losing the row leaves the paragraph ranging over a prefix §2 no longer declares.
        Assert.Contains("| Env var prefix | `RENDLIO_` |", section, StringComparison.Ordinal);

        foreach (string phrase in LoadBearing)
        {
            Assert.True(
                section.Contains(phrase, StringComparison.Ordinal),
                $"{Fs00} §2 no longer says \"{phrase}\". The `RENDLIO_*` namespace is a "
                    + "family-shared contract: the same name carries the same semantics in every "
                    + "Rendlio engine, an unrecognised name is ignored and never an error, and "
                    + "`RENDLIO_<ENGINE>_*` outranks the family name in one engine only. User "
                    + "CI files, Dockerfiles and manifests are written against that rule, and the "
                    + "ignore-unknown half of it ships inside binaries that cannot be amended "
                    + "afterwards — so it changes by RFC, not by editing this paragraph.");
        }
    }

    /// <summary>
    /// The body of <c>## 2. Product naming (fixed)</c>, its heading excluded. Bounded by the next
    /// <c>## </c> heading rather than read whole: the phrases above have to be in §2, and a §2
    /// that ran to the end of the document would find them anywhere below it.
    /// </summary>
    private static string SectionTwo()
    {
        string[] lines = File.ReadAllText(
                Path.Combine(RepoRoot(), Fs00.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## 2. ", StringComparison.Ordinal));
        Assert.True(start >= 0, $"{Fs00} has no '## 2.' heading.");

        int end = Array.FindIndex(
            lines,
            start + 1,
            line => line.StartsWith("## ", StringComparison.Ordinal));

        Assert.True(
            end > start,
            $"{Fs00} §2 is now the last section, so its bounds are the whole rest of the file.");

        return string.Join('\n', lines[(start + 1)..end]);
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
