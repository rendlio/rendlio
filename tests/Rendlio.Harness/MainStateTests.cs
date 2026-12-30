using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Rendlio.Harness;

/// <summary>
/// Who may write the tables in <c>data/benchmarks</c>, and which number they carry: <c>from-main.ps1</c>, which all the
/// programs that write one ask, over repositories of its own.
/// </summary>
public sealed partial class MainStateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("main-state-").FullName;

    public void Dispose()
    {
        // git writes its objects read-only, and Windows does not delete such a file.
        foreach (string file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// The engine is a folder of one repository and all of another. Both give its content one number, and it is that of
    /// main also on a branch where only a document, a test or a person's words are other ones.
    /// </summary>
    [Fact]
    public void The_same_content_has_one_number_wherever_it_lies()
    {
        string inside = Path.Combine(_folder, "one", "engine");
        string alone = Path.Combine(_folder, "two");
        Commit(Path.Combine(_folder, "one"), inside);
        Commit(alone, alone);

        var state = MainState.Of(inside);

        state.Refusal.ShouldBeNull();
        state.Note.ShouldBeNull();
        state.Number.ShouldBe(Git(inside, "rev-parse", "main:engine"));
        state.Number.ShouldBe(Git(alone, "rev-parse", "main^{tree}"));
        MainState.Of(alone).ShouldBe(state);

        Git(inside, "checkout", "-q", "-b", "words");
        Write(inside, "src/README.md", "other words");
        Write(inside, "tests/Rendlio.Text.Tests/WidthTests.cs", "another test");
        Write(inside, "tools/real-workbooks/reasons.json", "{ }");
        Write(inside, "data/benchmarks/real-files.md", "written a minute ago");
        Git(inside, "add", "-A");
        Git(inside, "commit", "-q", "-m", "words");
        MainState.Of(inside).ShouldBe(state, "none of them makes a number");

        // How the program that writes the tables stands: on main's commit, and on no branch.
        Git(inside, "checkout", "-q", "--detach", "main");
        MainState.Of(inside).ShouldBe(state);
    }

    [Theory]
    [InlineData("src/Width.cs", true)]
    [InlineData("src/Width.cs", false)]
    [InlineData("src/New.cs", false)]
    [InlineData("Directory.Packages.props", false)]
    [InlineData("tests/Rendlio.Harness.Pipeline/PageLikeness.cs", true)]
    [InlineData("spec/fixtures/REAL/new/input.xlsx", false)]
    public void What_makes_the_numbers_and_is_not_mains_is_refused_and_named(string file, bool committed)
    {
        Commit(_folder, _folder);
        Write(_folder, file, "one line more");
        if (committed)
        {
            Git(_folder, "checkout", "-q", "-b", "change");
            Git(_folder, "add", "-A");
            Git(_folder, "commit", "-q", "-m", "change");
        }

        var state = MainState.Of(_folder);

        state.ShouldBe(new MainState(
            null,
            "The tables are written once a day from main. Name before and after in your hand-over.\nNot main's here: " + file,
            null));
    }

    [Fact]
    public void Where_there_is_no_main_that_is_said_and_nothing_is_refused()
    {
        MainState.Of(_folder).ShouldBe(new MainState(null, null, Without("not a git repository")));

        Git(_folder, "init", "-q", "-b", "trunk");
        MainState.Of(_folder).ShouldBe(new MainState(null, null, Without("no branch of that name")));

        static string Without(string why) =>
            "There is no commit main here to compare with (" + why + "), so nobody can say whether these are main's numbers.";
    }

    /// <summary>git says nothing about a path that is not there, so a folder that got another name would guard nothing.</summary>
    [Fact]
    public void Everything_the_script_looks_at_is_there()
    {
        string script = File.ReadAllText(Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", "from-main.ps1"));
        string list = script[script.IndexOf("$makesTheNumbers = @(", StringComparison.Ordinal)..script.IndexOf("if ($Also)", StringComparison.Ordinal)];

        string[] paths = [.. Quoted().Matches(list).Select(static match => match.Groups[1].Value).Where(static path => !path.StartsWith(':'))];

        paths.ShouldContain("src");
        paths.Where(static path => !Path.Exists(Path.Combine(HarnessRepoPaths.Root, path))).ShouldBeEmpty();
    }

    [GeneratedRegex(@"'([^'\s]+)'")]
    private static partial Regex Quoted();

    /// <summary>A repository with an engine in it, committed to main.</summary>
    private static void Commit(string repository, string engine)
    {
        foreach (string file in (string[])
            ["src/Width.cs", "src/README.md", "tests/Rendlio.Harness.Pipeline/PageLikeness.cs", "Directory.Packages.props", "tools/real-workbooks/reasons.json"])
        {
            Write(engine, file, "one line");
        }

        Git(repository, "init", "-q", "-b", "main");
        Git(repository, "add", "-A");
        Git(repository, "commit", "-q", "-m", "engine");
    }

    private static void Write(string folder, string file, string text)
    {
        string path = Path.Combine(folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }

    private static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo(
            "git",
            ["-c", "user.name=Rendlio", "-c", "user.email=tests@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", .. arguments])
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using Process process = Process.Start(start).ShouldNotBeNull();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, errors.GetAwaiter().GetResult());
        return output.Trim();
    }
}
