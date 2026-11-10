using System.Globalization;
using Rendlio.Licensing;
using Rendlio.Ooxml;

namespace Rendlio.Cli;

/// <summary>
/// Everything this binary reads from outside its own arguments: the FS-12 §16 sandbox policy,
/// today's date, the environment, FS-15 §4's licence-discovery inputs, and — for FS-10 §2's
/// <c>-</c> input — standard input and where its bytes are staged.
/// </summary>
/// <remarks>
/// <para>
/// FS-00 §3 R4 keeps ambient state out of the engine, so every read of it is the host's. Naming them
/// as one value rather than passing them one by one does two things: it is what a later
/// command (<c>convert</c>) will need whole, and it puts the environment behind a
/// function a test can supply — a test that set <c>RENDLIO_TIMEOUT</c> in the process would be
/// setting it for every other test in the assembly, and for whichever of them the runner happened to
/// start next.
/// </para>
/// <para>
/// <see cref="Sandbox"/> is carried rather than derived from <see cref="Environment"/> because
/// FS-12 §16 reads the flag <b>once at process start</b> and <see cref="SandboxPolicy.Current"/> is
/// that read: deriving it per run would make a host that changed the variable mid-process get a
/// half-sandboxed one.
/// </para>
/// </remarks>
/// <param name="Sandbox">The FS-12 §16 policy in force.</param>
/// <param name="Today">
/// Today's date in UTC — FS-10 §2's default for <c>--reference-date</c>, which FS-10 §7.1 requires
/// the options echo to carry as a value rather than as a null.
/// </param>
/// <param name="Environment">
/// Reads one environment variable, <see langword="null"/> when it is not set. FS-12 §5's
/// <c>RENDLIO_MAX_*</c> registry is resolved through it.
/// </param>
public sealed record CliHost(
    SandboxPolicy Sandbox,
    DateOnly Today,
    Func<string, string?> Environment)
{
    /// <summary>
    /// FS-15 §4's discovery inputs for this run, with no <c>--license</c> path yet: the
    /// <c>RENDLIO_LICENSE</c> value, the working directory and the user profile directory.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An <c>init</c> property whose default probes <b>nothing</b>, deliberately. All three inputs
    /// are one per process, so a default that read them would make every test that did not think
    /// about licensing depend on whether the operator running the suite happens to have a
    /// <c>~/.rendlio/Rendlio.Sheets.license</c> or an exported <c>RENDLIO_LICENSE</c> — which
    /// changes exit codes (FS-15 §12). Nothing found is FS-15 §4 item 5, which is a stated outcome
    /// rather than a special case, so the safe default is also a real one.
    /// </para>
    /// <para>
    /// The explicit path is filled in per invocation with <c>with</c> rather than carried here: §4
    /// item 1 is argv's, and this record is what a run reads from <em>outside</em> its arguments.
    /// </para>
    /// </remarks>
    public LicenseProbe License { get; init; } = new(
        ExplicitPath: null,
        EnvironmentValue: null,
        WorkingDirectory: null,
        HomeDirectory: null);

    /// <summary>
    /// Which of FS-10 §6's two glyph forms this host's console can read.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The fallback is the default, and that is the safe direction.</b> §6 admits a "plain ASCII
    /// fallback when the console lacks Unicode", so a host that has not measured its console gets
    /// it — a summary in the fallback is legible on every console, where §6's own glyphs on a
    /// console that cannot carry them are the <c>U+FFFD</c> RE-281 measured. Only
    /// <see cref="Process"/> measures, because only a real process has a console to measure.
    /// </para>
    /// <para>
    /// Here rather than read where the summary is rendered, for the reason every other member of
    /// this record is here: it is ambient state, FS-00 §3 R4 makes reading it the host's job, and a
    /// test that had to set the process's console encoding would be setting it for every test
    /// sharing the host.
    /// </para>
    /// </remarks>
    public SummaryGlyphs Glyphs { get; init; } = SummaryGlyphs.Ascii;

    /// <summary>
    /// Opens the process's standard input — FS-10 §2's <c>&lt;input&gt; = -</c>. Nothing else in
    /// this binary reads it, and a run that names a path never calls it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A byte stream and not <c>Console.In</c>: a workbook is bytes, and a <see cref="TextReader"/>
    /// would decode them in the console's code page and hand back characters. <see cref="Stream"/>
    /// also means no newline translation, which on Windows would rewrite every <c>0x0A</c> inside a
    /// deflate stream.
    /// </para>
    /// <para>
    /// An <c>init</c> property with a default rather than a fourth positional parameter, so a row
    /// can be added without breaking a caller — <c>ConversionRequest</c>'s rule (FS-14 §7 rule 3).
    /// The default is <see cref="Stream.Null"/>, which is what "nothing was piped in" is: zero
    /// bytes, staged, and refused by FS-01 §1.1's sniff like any other non-workbook.
    /// </para>
    /// </remarks>
    public Func<Stream> StandardInput { get; init; } = static () => Stream.Null;

    /// <summary>
    /// Where FS-10 §2's piped bytes are staged: an absolute path, fixed for the life of the process
    /// (FS-10 <b>OPEN-17</b>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A value on the host and not a name <see cref="StdinStaging"/> composes for itself, for the
    /// reason <see cref="Today"/> is one: resolving it needs the temp directory and the process id,
    /// both ambient, and FS-00 §3 R4 puts every ambient read at this boundary. It also lets a test
    /// name its own directory, which is the only way "the staging file is gone afterwards" can be
    /// asserted without racing whatever else is in <c>TEMP</c>.
    /// </para>
    /// <para>
    /// <b>Why the process id is in the name.</b> Neither FS-10 §2 nor FS-12 §10 states a naming rule
    /// for this file — §10.1's <c>.rendlio-partial</c> is the output protocol's — so FS-10
    /// <b>OPEN-17</b> carries the question and this is its documented fallback. A wholly fixed name
    /// would be silently wrong: two <c>rendlio</c> processes piped in parallel by one build script
    /// would interleave their inputs into one file. Per-process is the right granularity and not
    /// merely a safe one, because a process has exactly one standard input — two concurrent piped
    /// conversions inside a single process are reading the same stream and are already incoherent.
    /// The id is ambient but neither a clock nor a random source, so RENDLIO002 is untouched and the
    /// name stays predictable enough to clean up after a crash, which is FS-12 §10.1's own reason
    /// for a fixed suffix.
    /// </para>
    /// </remarks>
    public string StdinStagingPath { get; init; } = DefaultStdinStagingPath();

    /// <summary>
    /// The values this process actually has.
    /// </summary>
    /// <returns>The host context for a real run.</returns>
    /// <remarks>
    /// <para>
    /// The one place in this binary that reads the clock. <see cref="DateTime.UtcNow"/> and not
    /// <c>DateTime.Now</c>: the latter is one of the three APIs RENDLIO002 bans outright, and a
    /// reference date that moved with the operator's time zone would make two runs of one workbook
    /// on one day disagree about which day it was.
    /// </para>
    /// <para>
    /// The console read is <see cref="ConsoleGlyphs"/>'s, and it reads <c>Console.Error</c> because
    /// stderr is the stream FS-10 §1 sends every human line to. The standard-output side of
    /// <see cref="Console"/> is untouched anywhere in this project — <c>StreamDisciplineTests</c>
    /// holds that at the source level — and its encoding would in any case be the wrong question to
    /// ask about stderr's bytes.
    /// </para>
    /// </remarks>
    public static CliHost Process() => new(
        SandboxPolicy.Current,
        DateOnly.FromDateTime(DateTime.UtcNow),
        static name => System.Environment.GetEnvironmentVariable(name))
    {
        License = LicenseProbe.FromProcess(),
        Glyphs = ConsoleGlyphs(),
        StandardInput = Console.OpenStandardInput,
    };

    /// <summary>
    /// Which of FS-10 §6's forms this process's stderr can carry.
    /// </summary>
    /// <returns>The glyph set, defaulting to §6's ASCII fallback whenever it cannot be sure.</returns>
    /// <remarks>
    /// <para>
    /// <b>Redirection is the first question and it is disqualifying.</b> A pipe negotiates no
    /// encoding: what a consumer decodes the bytes as is the consumer's business, and this repo has
    /// measured what that costs — RE-281 records a published apphost writing redirected stderr in
    /// the Windows console's OEM code page, where <c>→</c> and <c>·</c> reach the reader as
    /// <c>U+FFFD</c>. So a redirected stderr gets §6's fallback whatever any encoding property
    /// claims, and that is also the standing rule the rest of this binary already keeps: every
    /// string it prints is ASCII (<c>docs/DEVELOPMENT.md</c> §6 row 5), asserted on the spawned
    /// binary's raw bytes by <c>CliExitCodeLadderTests</c>.
    /// </para>
    /// <para>
    /// <b>Only an attached console is asked the second question</b>, and there the property is the
    /// consumer's own decoder rather than a guess about one — a terminal reads what this process
    /// writes, in the encoding this process is writing. FS-10 <b>OPEN-2</b> is still open over
    /// exactly that ground ("test on Windows Terminal + legacy conhost during M1 hardening"); what
    /// ships meanwhile is a measurement rather than a platform assumption, and it degrades to the
    /// documented fallback in every case it cannot answer.
    /// </para>
    /// </remarks>
    private static SummaryGlyphs ConsoleGlyphs()
    {
        try
        {
            return Console.IsErrorRedirected
                ? SummaryGlyphs.Ascii
                : SummaryGlyphs.For(Console.Error.Encoding);
        }
        catch (Exception failure) when (failure is IOException or PlatformNotSupportedException)
        {
            // A host with no console attached, or a platform that does not implement the property.
            // Both mean the same thing here: nothing has shown this stream can carry §6's glyphs.
            return SummaryGlyphs.Ascii;
        }
    }

    /// <summary>
    /// The staging path a real process uses: <c>rendlio-stdin-&lt;pid&gt;.rendlio-input</c> in the
    /// OS temp directory.
    /// </summary>
    /// <returns>The absolute path.</returns>
    /// <remarks>
    /// Kept short deliberately. A CI agent's temp directory can already be most of a Windows
    /// <c>MAX_PATH</c>, and a staging file that cannot be created is a piped conversion that cannot
    /// run at all.
    /// </remarks>
    public static string DefaultStdinStagingPath() => System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        StdinStaging.NamePrefix
            + System.Environment.ProcessId.ToString(CultureInfo.InvariantCulture)
            + StdinStaging.NameSuffix);

    /// <summary>
    /// The FS-12 §5 limits registry for this run, after the environment.
    /// </summary>
    /// <returns>The limits, before any CLI flag is applied.</returns>
    /// <exception cref="LimitOverrideException">
    /// An override is set to a value FS-12 §5 cannot read. §5 classes it as a usage error, exit 3 —
    /// see the caller, which refuses with the exception's own message.
    /// </exception>
    public ResourceLimits Limits() => ResourceLimits.FromEnvironment(Environment);
}
