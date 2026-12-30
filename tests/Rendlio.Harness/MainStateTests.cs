using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Harness;

/// <summary>
/// Who may write the tables in <c>data/benchmarks</c>, and which number they carry: <c>from-main.ps1</c>, which all the
/// programs that write one ask, over repositories of its own.
/// </summary>
public sealed partial class MainStateTests : IDisposable
{
    private const string Refused = "The tables are written once a day from main. Name before and after in your hand-over.";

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
            Refused + "\nNot main's here: " + file,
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

    /// <summary>
    /// Whoever may not publish does not wait for it: the script says so before it builds anything. On main it goes on, and
    /// here that is to a program that is not there.
    /// </summary>
    [Fact]
    public void The_script_that_measures_the_workbooks_asks_before_it_builds()
    {
        string scripts = Path.Combine(_folder, "tools", "real-workbooks");
        Directory.CreateDirectory(scripts);
        foreach (string script in (string[])["run.ps1", "from-main.ps1"])
        {
            File.Copy(Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", script), Path.Combine(scripts, script));
        }

        Write(_folder, "store/groups.json", "{}");
        Commit(_folder, _folder);

        (int exit, string output, string errors) = Publish();
        exit.ShouldBe(1);
        (output + errors).ShouldContain("src/Rendlio.Cli does not build.");
        errors.ShouldNotContain(Refused);

        Write(_folder, "src/Width.cs", "one line more");
        (exit, output, errors) = Publish();
        exit.ShouldBe(2);
        output.ShouldBeEmpty("nothing is built");
        errors.ShouldEndWith(Refused + "\nNot main's here: src/Width.cs");

        (int Exit, string Output, string Errors) Publish() =>
            Run("pwsh", _folder, [], "-NoProfile", "-NonInteractive", "-File", Path.Combine(scripts, "run.ps1"), "-Store", Path.Combine(_folder, "store"), "-Publish");
    }

    /// <summary>
    /// The program under that script writes the table, so it asks as well. Here it measures this engine, and git is told of
    /// a repository with another one on main.
    /// </summary>
    [Fact]
    public void The_program_that_measures_the_workbooks_asks_too()
    {
        Commit(_folder, _folder);
        Write(_folder, "store/groups.json", "{}");

        (int exit, string output, string errors) = Run(
            "dotnet",
            HarnessRepoPaths.Root,
            new() { ["GIT_DIR"] = Path.Combine(_folder, ".git"), ["GIT_WORK_TREE"] = HarnessRepoPaths.Root },
            Path.Combine(AppContext.BaseDirectory, "real-workbooks.dll"),
            "measure", "--store", Path.Combine(_folder, "store"), "--out", Path.Combine(_folder, "out"), "--only", "time-sheet", "--publish");

        exit.ShouldBe(2);
        output.ShouldBeEmpty("nothing is measured");
        errors.ShouldStartWith("Not published: " + Refused + "\nNot main's here: ");
    }

    /// <summary>git says nothing about a path that is not there, so a folder that got another name would guard nothing.</summary>
    [Fact]
    public void Everything_the_script_looks_at_is_there()
    {
        string[] paths = LookedAt();

        paths.ShouldContain("src");
        paths.Where(static path => !Path.Exists(Path.Combine(HarnessRepoPaths.Root, path))).ShouldBeEmpty();
    }

    /// <summary>
    /// A project of the engine also builds in what lies outside <c>src</c>: the shapes, the icons, the heights of Excel's
    /// lines. A change of such a file moves pages as a change of the code does.
    /// </summary>
    [Fact]
    public void Everything_the_engine_is_built_from_is_looked_at()
    {
        string[] paths = LookedAt();

        string[] outside =
        [
            .. Directory.EnumerateFiles(Path.Combine(HarnessRepoPaths.Root, "src"), "*.csproj", SearchOption.AllDirectories)
                .SelectMany(BuiltIn)
                .Where(static file => !file.StartsWith("src/", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        outside.ShouldContain("spec/drawing/preset-geometries.json");
        outside.Where(file => !paths.Any(path => file == path || file.StartsWith(path + "/", StringComparison.Ordinal))).ShouldBeEmpty();
    }

    /// <summary>The files a project builds in, from the folder of the engine.</summary>
    private static IEnumerable<string> BuiltIn(string project) =>
        XDocument.Load(project).Descendants()
            .Where(static item => item.Name.LocalName is "EmbeddedResource" or "Compile")
            .SelectMany(static item => ((string?)item.Attribute("Include") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(file => Path.GetFullPath(file.Replace('\\', '/'), Path.GetDirectoryName(project)!))
            .Select(static file => Path.GetRelativePath(HarnessRepoPaths.Root, file).Replace('\\', '/'));

    /// <summary>The paths the script holds against main's.</summary>
    private static string[] LookedAt()
    {
        string script = File.ReadAllText(Path.Combine(HarnessRepoPaths.Root, "tools", "real-workbooks", "from-main.ps1"));
        string list = script[script.IndexOf("$makesTheNumbers = @(", StringComparison.Ordinal)..script.IndexOf("if ($Also)", StringComparison.Ordinal)];
        return [.. Quoted().Matches(list).Select(static match => match.Groups[1].Value).Where(static path => !path.StartsWith(':'))];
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
        (int exit, string output, string errors) = Run(
            "git",
            folder,
            [],
            ["-c", "user.name=Rendlio", "-c", "user.email=tests@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", .. arguments]);
        exit.ShouldBe(0, errors);
        return output;
    }

    private static (int Exit, string Output, string Errors) Run(
        string program, string folder, Dictionary<string, string> environment, params string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start).ShouldNotBeNull();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, Said(output), Said(errors.GetAwaiter().GetResult()));

        static string Said(string text) => text.ReplaceLineEndings("\n").Trim();
    }
}
