using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <see cref="SandboxRefusal"/>'s own contract — the argument boundary, and the branch a
/// non-sandboxed run takes.
/// </summary>
/// <remarks>
/// What this type <em>does</em> under the sandbox is asserted end to end by
/// <see cref="SandboxOptionsCliFixtureTests"/>, against the spawned binary with
/// <c>RENDLIO_SANDBOX=1</c> actually set, which is the only place FS-12 §16's read-once flag is real.
/// These rows are the two things a spawned run cannot reach: the preconditions, and the empty
/// result every unsandboxed invocation of the whole CLI depends on.
/// </remarks>
public sealed class SandboxRefusalTests
{
    [Fact]
    public void Nothing_is_refused_outside_sandbox_mode()
    {
        // The branch every ordinary conversion takes. It is exercised implicitly by every other
        // test in this assembly — which is exactly why it is worth one direct row: a `For` that
        // returned a refusal here would red the whole suite at once and diagnose none of it.
        SandboxRefusal.For(
                SandboxPolicy.Off,
                Parse("--fonts-dir", "fonts", "--use-system-fonts"),
                CliRun.Host)
            .ShouldBeEmpty();
    }

    [Fact]
    public void An_option_no_deny_list_row_names_is_not_refused_under_the_sandbox()
    {
        // §16 hardens a run rather than stopping it, so the sweep has to be a deny-list and not an
        // allow-list. `--culture` is this front's own row and is on neither.
        SandboxRefusal.For(SandboxPolicy.On, Parse(CliGrammar.CultureOption, "de-DE"), CliRun.Host)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Refusing_nothing_is_refused_rather_than_printed_as_a_bare_remedy()
    {
        // The precondition the `<param>` states, enforced where it is stated. With no message above
        // it the remedy line would be the whole of what a user is told, at exit 3 — a refusal that
        // names nothing, which is what FS-10 §4's "message says exactly what and the remedy" rules
        // out. Unreachable from either call site; a third one that forgot the guard would find it.
        using var diagnostics = new StringWriter();

        Should.Throw<ArgumentOutOfRangeException>(
            () => SandboxRefusal.Refuse(diagnostics, []));

        diagnostics.ToString().ShouldBeEmpty(
            "the guard runs before anything is written, so a caller's mistake leaves no half-refusal "
            + "on stderr.");
    }

    [Fact]
    public void Both_arguments_are_checked_at_the_boundary()
    {
        using var diagnostics = new StringWriter();

        Should.Throw<ArgumentNullException>(
            static () => SandboxRefusal.For(null!, Parse(), CliRun.Host));
        Should.Throw<ArgumentNullException>(
            static () => SandboxRefusal.For(SandboxPolicy.On, null!, CliRun.Host));
        Should.Throw<ArgumentNullException>(
            static () => SandboxRefusal.For(SandboxPolicy.On, Parse(), null!));
        Should.Throw<ArgumentNullException>(() => SandboxRefusal.Refuse(null!, ["W8112: x"]));
        Should.Throw<ArgumentNullException>(() => SandboxRefusal.Refuse(diagnostics, null!));
    }

    /// <summary>A <c>convert</c> command line that matched the grammar.</summary>
    private static ParsedCommandLine Parse(params string[] options)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", CliGrammar.ShortOutputOption, "out.pdf", .. options],
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }
}
