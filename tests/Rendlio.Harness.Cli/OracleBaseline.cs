using System.Globalization;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One oracle baseline key — an Excel build and the channel it came from, which FS-13 §2.3 makes
/// the pair that identifies how a baseline was produced.
/// </summary>
/// <param name="Build">Excel build number, e.g. <c>16.0.19029.20144</c>.</param>
/// <param name="Channel">Channel code, e.g. <c>MEC</c> for Monthly Enterprise Channel.</param>
/// <remarks>
/// <para><strong>Plain strings, deliberately.</strong> Nothing here knows what Excel is. §2.3's tree
/// is the scorer's business as much as the rig runner's — <c>harness score</c> resolves a baseline
/// directory, <c>harness rebaseline</c> compares two of them, <c>harness oracle-export</c> asks which
/// files lack one — so the layout lives in the family-shared harness and the Windows-only runner
/// reads it from here. The dependency runs that way and never the other (see the csproj).</para>
/// <para><strong>Why a type rather than the joined string.</strong> The directory name is
/// <c>&lt;build&gt;-&lt;channelCode&gt;</c> and the two halves are separately meaningful: §2.4 orders
/// baselines by build to keep the last two, and a channel move is a different event from a build
/// move. Passing the joined name around would make both of those a string split at every call site,
/// each free to disagree about which <c>-</c> separates them.</para>
/// </remarks>
internal sealed record OracleBaseline(string Build, string Channel)
{
    /// <summary>How many baseline trees FS-13 §2.4 step 2 retains.</summary>
    internal const int RetainedBuilds = 2;

    /// <summary>The <c>&lt;build&gt;-&lt;channelCode&gt;</c> directory name of FS-13 §2.3.</summary>
    internal string Directory => Build + "-" + Channel;

    /// <summary>
    /// Parses a <c>&lt;build&gt;-&lt;channelCode&gt;</c> directory name.
    /// </summary>
    /// <param name="name">The directory name, or the value of <c>--build</c>.</param>
    /// <param name="baseline">The parsed baseline, or null.</param>
    /// <returns><see langword="true"/> when the name is one FS-13 §2.3 can spell.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <remarks>
    /// Split on the LAST <c>-</c>, which is unambiguous because a build is digits and dots and a
    /// channel code is letters and digits: neither half may carry a <c>-</c> of its own. Rejecting
    /// rather than salvaging is the point — a directory this cannot name is a directory
    /// <see cref="Directory"/> could not have written, so accepting it would let a run score against
    /// a tree nothing produced.
    /// </remarks>
    internal static bool TryParse(string name, out OracleBaseline? baseline)
    {
        ArgumentNullException.ThrowIfNull(name);

        baseline = null;
        int separator = name.LastIndexOf('-');
        if (separator <= 0 || separator == name.Length - 1)
        {
            return false;
        }

        string build = name[..separator];
        string channel = name[(separator + 1)..];
        if (!IsBuild(build) || !IsChannel(channel))
        {
            return false;
        }

        baseline = new OracleBaseline(build, channel);
        return true;
    }

    /// <summary>
    /// Whether a token is a build number: two or more dot-separated runs of ASCII digits, e.g.
    /// <c>16.0.19029.20144</c>.
    /// </summary>
    /// <param name="build">The candidate.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="build"/> is null.</exception>
    /// <remarks>
    /// Two components at minimum, because a bare <c>16</c> in a directory name would be a version
    /// nobody could re-derive an export from. Digits only: <c>Application.Build</c> and the registry's
    /// <c>VersionToReport</c> both report numbers, and admitting a letter here would admit
    /// <c>16.0.19029.20144-beta</c>, whose last <c>-</c> is not the channel separator.
    /// </remarks>
    internal static bool IsBuild(string build)
    {
        ArgumentNullException.ThrowIfNull(build);

        string[] components = build.Split('.');
        return components.Length >= 2
            && Array.TrueForAll(components, component =>
                component.Length > 0 && component.All(char.IsAsciiDigit));
    }

    /// <summary>
    /// Whether a token is a channel code: ASCII letters and digits, e.g. <c>MEC</c>.
    /// </summary>
    /// <param name="channel">The candidate.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="channel"/> is null.</exception>
    /// <remarks>
    /// No <c>-</c> and no <c>.</c>, which is what keeps <see cref="TryParse"/>'s split unambiguous.
    /// Case is not constrained: FS-13 §2.3 writes <c>MEC</c> and FS-13 OPEN-2 has not chosen the
    /// channel yet, so spelling a code the FS has not written is not this parser's decision to make.
    /// </remarks>
    internal static bool IsChannel(string channel)
    {
        ArgumentNullException.ThrowIfNull(channel);

        return channel.Length > 0 && channel.All(char.IsAsciiLetterOrDigit);
    }

    /// <summary>
    /// Orders two baselines newest-first — the order FS-13 §2.4 step 2's "keep the last 2 builds"
    /// is stated in.
    /// </summary>
    /// <param name="left">One baseline.</param>
    /// <param name="right">The other.</param>
    /// <returns>Negative when <paramref name="left"/> is the newer.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Component by component as numbers, not as text: ordinally, <c>16.0.9</c> sorts after
    /// <c>16.0.19029</c>, and a retention rule that dropped the newer tree because its build number
    /// had fewer digits would delete the baseline every score is measured against. A component
    /// missing from the shorter build counts as zero. Ties break on the channel code, ordinally, so
    /// the order is total and two runs agree.
    /// </remarks>
    internal static int CompareNewestFirst(OracleBaseline left, OracleBaseline right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        string[] mine = left.Build.Split('.');
        string[] theirs = right.Build.Split('.');

        for (int index = 0; index < Math.Max(mine.Length, theirs.Length); index++)
        {
            int comparison = Component(theirs, index).CompareTo(Component(mine, index));
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return string.CompareOrdinal(left.Channel, right.Channel);
    }

    /// <summary>
    /// Which baseline trees FS-13 §2.4 step 2 keeps and which may be deleted.
    /// </summary>
    /// <param name="present">The baselines that exist, in any order.</param>
    /// <param name="keep">How many to retain; <see cref="RetainedBuilds"/> is the FS's number.</param>
    /// <returns>The retained and the droppable trees, each newest-first.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="present"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keep"/> is less than one.</exception>
    /// <remarks>
    /// <strong>This says what may go, never that anything must.</strong> Deleting an oracle tree
    /// deletes real Excel output that cost a full corpus export to produce, so the decision is
    /// §2.4's review step and the caller's, and a caller that has pinned a build must check the pin
    /// is among the retained before acting: a config pinning a third-newest build would otherwise
    /// have its own baseline listed as droppable, which is a rig fault rather than an instruction.
    /// </remarks>
    internal static Retention Retain(IEnumerable<OracleBaseline> present, int keep = RetainedBuilds)
    {
        ArgumentNullException.ThrowIfNull(present);
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, 1);

        OracleBaseline[] ordered = [.. present.Order(Comparer<OracleBaseline>.Create(CompareNewestFirst))];
        return new Retention([.. ordered.Take(keep)], [.. ordered.Skip(keep)]);
    }

    private static long Component(string[] components, int index) =>
        index < components.Length
            && long.TryParse(components[index], NumberStyles.None, CultureInfo.InvariantCulture, out long value)
                ? value
                : 0;

    /// <summary>The outcome of one retention pass over the baseline trees on disk.</summary>
    /// <param name="Retained">The trees FS-13 §2.4 step 2 keeps, newest first.</param>
    /// <param name="Droppable">The trees past the retention window, newest first.</param>
    internal sealed record Retention(
        IReadOnlyList<OracleBaseline> Retained,
        IReadOnlyList<OracleBaseline> Droppable);
}
