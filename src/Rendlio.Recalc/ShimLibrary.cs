using System.Reflection;
using System.Runtime.InteropServices;

namespace Rendlio.Recalc;

/// <summary>
/// Where <c>rendlio_recalc_shim</c> is found, and the <see cref="NativeLibrary"/> resolver that
/// finds it — FS-11 §5.3's <c>runtimes/&lt;rid&gt;/native/</c> layout, resolved by this assembly
/// rather than by the host.
/// </summary>
/// <remarks>
/// <para><b>The host's own RID probing does not reach this library, which is why this type
/// exists.</b> <c>src/Rendlio.Recalc/Rendlio.Recalc.csproj</c> records the measurement: RID-graph
/// probing is driven by <c>runtimeTargets</c> rows in <c>&lt;app&gt;.deps.json</c>, which a NuGet
/// package produces and a loose file copied by a <c>None</c> item does not — a
/// framework-dependent publish emits a row for HarfBuzzSharp, which arrives as a package, and no
/// row of any kind for the shim. A <c>[LibraryImport]</c> with no resolver would therefore throw
/// <see cref="DllNotFoundException"/> on every shipped build, which FS-11 §2.7 (g) case 1 turns
/// into a permanent, silent <c>EngineUnavailable</c>: the library never loads once in production
/// and every conversion reports it as though nobody had built it.</para>
/// <para><b>The absent case is the ordinary one.</b> <c>artifacts/native/</c> is git-ignored and
/// the csproj glob matches nothing on a fresh checkout, so a build with no library is not a
/// misconfiguration — it is the state of every checkout that has not run the container build. This
/// type answers it with a detail string naming <c>tools/recalc-shim/build.ps1</c>, never with an
/// exception.</para>
/// </remarks>
internal static class ShimLibrary
{
    /// <summary>
    /// The library name every <c>[LibraryImport]</c> in this assembly names, and the one the
    /// resolver below answers for. It is the crate's <c>[lib] name</c>, so the platform-decorated
    /// file names follow from it rather than being written down a second time.
    /// </summary>
    internal const string Name = "rendlio_recalc_shim";

    /// <summary>The build that produces the library, named in every unavailability detail.</summary>
    internal const string BuildCommand = "pwsh -File tools/recalc-shim/build.ps1";

    /// <summary>FS-11 §5.3's directory under the application base.</summary>
    private const string RuntimesDirectory = "runtimes";

    /// <summary>FS-11 §5.3's leaf directory under each RID.</summary>
    private const string NativeDirectory = "native";

    private static readonly object InstallLock = new();

    private static bool _installed;

    /// <summary>
    /// Installs the resolver exactly once for this assembly, and reports a failure to install
    /// rather than raising it.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> when the resolver is in place, or why it is not — which is then the
    /// FS-11 §2.7 (g) case 1 detail.
    /// </returns>
    /// <remarks>
    /// <para><b>Not a static constructor.</b> <see cref="NativeLibrary.SetDllImportResolver"/>
    /// throws <see cref="InvalidOperationException"/> when an assembly already has one, and a
    /// static constructor that throws poisons its type for the life of the process with a
    /// <see cref="TypeInitializationException"/> — so a second install attempt would turn a
    /// recoverable "engine unavailable" into an unrecoverable failure of every later call,
    /// including the ones that would have reported it properly.</para>
    /// <para>Idempotent and locked because a host may create two conversions on two threads and
    /// both would reach this on the way to their first ABI call.</para>
    /// </remarks>
    internal static string? EnsureResolverInstalled()
    {
        lock (InstallLock)
        {
            if (_installed)
            {
                return null;
            }

            try
            {
                NativeLibrary.SetDllImportResolver(typeof(ShimLibrary).Assembly, Resolve);
                _installed = true;
                return null;
            }
            catch (Exception failure) when (failure is InvalidOperationException or ArgumentNullException)
            {
                return "the native-library resolver could not be installed for "
                    + typeof(ShimLibrary).Assembly.GetName().Name
                    + ": "
                    + failure.Message;
            }
        }
    }

    /// <summary>
    /// The shim's file name on this platform — the decoration <c>cdylib</c> emits, which is what
    /// <c>tools/recalc-shim/build.ps1</c> and <c>.github/workflows/build.yml</c> both copy.
    /// </summary>
    /// <returns><c>rendlio_recalc_shim.dll</c>, <c>librendlio_recalc_shim.so</c> or <c>.dylib</c>.</returns>
    internal static string FileName()
    {
        if (OperatingSystem.IsWindows())
        {
            return Name + ".dll";
        }

        return OperatingSystem.IsMacOS() ? "lib" + Name + ".dylib" : "lib" + Name + ".so";
    }

    /// <summary>
    /// The runtime identifiers the layout is probed under, most specific first.
    /// </summary>
    /// <returns>The candidates, without duplicates.</returns>
    /// <remarks>
    /// <see cref="RuntimeInformation.RuntimeIdentifier"/> is what the host itself would use and is
    /// asked first. The derived <c>&lt;os&gt;-&lt;arch&gt;</c> is the fallback for a runtime whose
    /// own RID is narrower than the four FS-11 §5.3 ships — a <c>linux-musl-x64</c> host, say —
    /// where the portable directory is still the right one to load from if it is there.
    /// </remarks>
    internal static IReadOnlyList<string> RuntimeIdentifiers()
    {
        List<string> candidates = [RuntimeInformation.RuntimeIdentifier];

        string? os = OperatingSystem.IsWindows() ? "win"
            : OperatingSystem.IsMacOS() ? "osx"
            : OperatingSystem.IsLinux() ? "linux"
            : null;

        string? architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            Architecture.Arm => "arm",
            _ => null,
        };

        if (os is not null && architecture is not null)
        {
            string portable = os + "-" + architecture;
            if (!candidates.Contains(portable, StringComparer.Ordinal))
            {
                candidates.Add(portable);
            }
        }

        return candidates;
    }

    /// <summary>
    /// Probes for the library beneath <paramref name="baseDirectory"/> without loading it.
    /// </summary>
    /// <param name="baseDirectory">
    /// The application base to probe. Production passes <see cref="AppContext.BaseDirectory"/>;
    /// the native test lane passes a directory of its own to exercise the absent case.
    /// </param>
    /// <param name="path">The library that was found, or the empty string.</param>
    /// <param name="detail">
    /// Why nothing was found, in the words FS-11 §2.7 (g) case 1 carries into FS-04's W2502, or the
    /// empty string when it was.
    /// </param>
    /// <returns><see langword="true"/> when a library file exists at one of the probed paths.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseDirectory"/> is null.</exception>
    /// <remarks>
    /// <para>Probing is separated from loading so that FS-11 §2.7 (g) case 1's <em>detail</em> can
    /// name the locations that were tried. A bare <see cref="DllNotFoundException"/> message names
    /// the library and no directory, which tells a reader nothing about whether the build step was
    /// skipped or the layout is wrong.</para>
    /// <para><b>The locations are named relative to the application base, and the base itself is
    /// not printed.</b> <c>Rendlio.Engine</c>'s composition (RE-1460) carries
    /// this string into the compat report as FS-04 §5.11's <c>{reason}</c>, and a report is FS-00
    /// §3 R4's output: identical input bytes and identical options must produce identical report
    /// bytes, which an absolute path makes false on the next machine. The same reasoning is already
    /// in FS-10 §7.1's keeping stream endpoints out of the options echo — the request carries no
    /// paths at all — so a host path arriving here through the engine would be the one that got in.
    /// What is left says everything a reader can act on: the RID directory the layout wants, the
    /// flattened fallback, and the command that produces the file.</para>
    /// </remarks>
    internal static bool TryResolvePath(string baseDirectory, out string path, out string detail)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);

        string file = FileName();
        List<string> tried = [];

        foreach (string rid in RuntimeIdentifiers())
        {
            string candidate = Path.Combine(baseDirectory, RuntimesDirectory, rid, NativeDirectory, file);

            // Written with '/' rather than the host's separator, so the message does not gain a
            // second axis of variation beyond the RID it already names.
            tried.Add(RuntimesDirectory + "/" + rid + "/" + NativeDirectory + "/" + file);
            if (File.Exists(candidate))
            {
                path = candidate;
                detail = string.Empty;
                return true;
            }
        }

        // The flattened layout a self-contained publish leaves package natives in. The csproj
        // measured that this library is NOT flattened there, so this is a fallback rather than the
        // path — but a host that stages the library beside the assembly by hand is exactly the
        // deployment FS-11 §5.3 does not forbid, and refusing to look costs nothing to support.
        string beside = Path.Combine(baseDirectory, file);
        tried.Add(file);
        if (File.Exists(beside))
        {
            path = beside;
            detail = string.Empty;
            return true;
        }

        path = string.Empty;
        detail = "the native formula-engine shim (" + file + ") is not beside this build. "
            + "Looked under the application base for: " + string.Join("; ", tried)
            + ". Build it with `" + BuildCommand + "`.";
        return false;
    }

    /// <summary>
    /// The <see cref="DllImportResolver"/> this assembly installs — FS-11 §5.3's layout, then the
    /// runtime's own resolution.
    /// </summary>
    /// <param name="libraryName">The name on the <c>[LibraryImport]</c>.</param>
    /// <param name="assembly">The assembly that declared it.</param>
    /// <param name="searchPath">The declared search path, unused: this probe is absolute.</param>
    /// <returns>The loaded module, or <see cref="IntPtr.Zero"/> to fall through to the default.</returns>
    /// <remarks>
    /// Returning <see cref="IntPtr.Zero"/> rather than throwing is the documented way to decline:
    /// the runtime then tries its own resolution, so a deployment that <em>does</em> carry a
    /// <c>runtimeTargets</c> row — a future package build — still works without this resolver being
    /// in the way.
    /// </remarks>
    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, Name, StringComparison.Ordinal))
        {
            return nint.Zero;
        }

        if (!TryResolvePath(AppContext.BaseDirectory, out string path, out _))
        {
            return nint.Zero;
        }

        return NativeLibrary.TryLoad(path, out nint handle) ? handle : nint.Zero;
    }
}
