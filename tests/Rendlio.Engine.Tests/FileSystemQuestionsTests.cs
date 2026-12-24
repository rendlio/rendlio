namespace Rendlio.Engine.Tests;

/// <summary>
/// What the FS-12 §10 protocol asks the file system. On a network folder every question is a round
/// trip: the first build of 1.0.2 asked ten times as many as 1.0.1, and sets that 1.0.1 delivered then
/// ran into the time limit. So the questions are counted here, and the answers of file systems this
/// repo's machines do not have are given by hand.
/// </summary>
public sealed class FileSystemQuestionsTests
{
    private const string Input = "the input workbook itself";

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 9)]
    public void Every_file_of_a_set_costs_the_same_few_questions_however_deep_the_folder_lies(
        bool existing, int perFile)
    {
        // A new file: its name and its temp name as it is written; its name and its temp file at the
        // look; its name before the rename. One that is there: its number each of the three times, and
        // once whether it may be replaced. Exact, so that whoever adds a question sees what it costs a
        // set of three hundred files.
        int few = Asked(existing, files: 10, deep: false);
        int many = Asked(existing, files: 30, deep: false);
        int fewDeep = Asked(existing, files: 10, deep: true);
        int manyDeep = Asked(existing, files: 30, deep: true);

        (many - few).ShouldBe(20 * perFile);
        (manyDeep - fewDeep).ShouldBe(20 * perFile);

        // What is left is asked once for the whole run: the folder, the workbook and the report.
        (few - (10 * perFile)).ShouldBeLessThan(25);
    }

    [Fact]
    public void Without_file_numbers_the_folders_of_a_set_are_still_followed_once()
    {
        // The text is compared then, with its links followed, and that asks about every folder of the
        // path. They are the same folders for every file of the set.
        int few = Asked(existing: false, files: 10, deep: true, numbered: false);
        int many = Asked(existing: false, files: 30, deep: true, numbered: false);

        (many - few).ShouldBe(20 * 5);
    }

    [Fact]
    public void Without_file_numbers_the_input_is_still_recognised_through_a_link_to_its_folder()
    {
        TheInputIsRecognisedThroughALinkToItsFolder(new Questions { Number = static (_, _) => null });
    }

    [Fact]
    public void A_share_that_numbers_a_file_anew_each_time_does_not_cost_the_input()
    {
        // Two numbers that differ are then no proof of two files, so the text has the last word.
        TheInputIsRecognisedThroughALinkToItsFolder(
            new Questions { Number = static (_, asked) => new FileKey(1, 0, (ulong)asked) });
    }

    [Fact]
    public void Two_folders_that_hold_files_of_one_name_are_not_taken_for_one()
    {
        // The same doubt must not refuse a rightful output: one name in two folders.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("out");
        string book = directory.Plant("book.pdf", "the workbook");
        var ask = new Questions { Number = static (_, asked) => new FileKey(1, 0, (ulong)asked) };
        using var scope = new PartialOutputScope(null, TransientLockRetry.Default, ask);
        scope.Reserve(book, Input);

        scope.Write(directory.PathTo("out/book.pdf"), OutputFixtures.Document("%PDF"));
        scope.CommitAll();

        directory.Read("out/book.pdf").ShouldBe("%PDF");
        directory.Read("book.pdf").ShouldBe("the workbook");
    }

    [Fact]
    public void A_folder_that_changes_while_the_pages_are_written_is_asked_about_again_before_any_is_replaced()
    {
        // Folders are remembered, and this is how far: the reserved path leads somewhere else when the
        // pages are written, and into the output folder when they are to be put in place.
        using var directory = new OutputDirectory();
        directory.PlantDirectory("elsewhere");
        directory.PlantDirectory("out");
        directory.Plant("out/page-1.png", "older page 1");
        string link = directory.PathTo("link");
        Shell.FolderLink(link, directory.PathTo("elsewhere"));
        using (var scope = new PartialOutputScope())
        {
            scope.Reserve(Path.Combine(link, "page-2.png"), Input);
            scope.Write(directory.PathTo("out/page-1.png"), OutputFixtures.Document("page 1"));
            scope.Write(directory.PathTo("out/page-2.png"), OutputFixtures.Document("page 2"));

            Shell.RemoveFolderLink(link);
            Shell.FolderLink(link, directory.PathTo("out"));
            directory.Plant("out/page-2.png", "the workbook");

            Should.Throw<ReservedOutputPathException>(scope.CommitAll)
                .Message.ShouldBe("this run would write 'page-2.png', and that is the input workbook itself");
        }

        directory.Read("out/page-1.png").ShouldBe("older page 1");
        directory.Read("out/page-2.png").ShouldBe("the workbook");
        Directory.GetFiles(directory.PathTo("out")).Length.ShouldBe(2);
        Shell.RemoveFolderLink(link);
    }

    [Fact]
    public void The_files_to_keep_are_looked_for_again_before_a_leftover_is_deleted()
    {
        using var directory = new OutputDirectory();
        directory.PlantDirectory("elsewhere");
        directory.PlantDirectory("out");
        string link = directory.PathTo("link");
        Shell.FolderLink(link, directory.PathTo("elsewhere"));
        using (var scope = new PartialOutputScope())
        {
            scope.Reserve(Path.Combine(link, "page.png.rendlio-partial"), Input);
            Shell.RemoveFolderLink(link);
            Shell.FolderLink(link, directory.PathTo("out"));
            directory.Plant("out/page.png.rendlio-partial", "the workbook");

            Should.Throw<ReservedOutputPathException>(
                () => scope.Write(directory.PathTo("out/page.png"), OutputFixtures.Document("page")));
        }

        directory.Read("out/page.png.rendlio-partial").ShouldBe("the workbook");
        Shell.RemoveFolderLink(link);
    }

    private static void TheInputIsRecognisedThroughALinkToItsFolder(Questions ask)
    {
        using var directory = new OutputDirectory();
        directory.PlantDirectory("books");
        directory.Plant("books/page-2.png", "the workbook");
        directory.Plant("books/page-1.png", "older page 1");
        string link = directory.PathTo("link");
        Shell.FolderLink(link, directory.PathTo("books"));
        using (var scope = new PartialOutputScope(null, TransientLockRetry.Default, ask))
        {
            scope.Reserve(Path.Combine(link, "page-2.png"), Input);
            scope.Write(directory.PathTo("books/page-1.png"), OutputFixtures.Document("page 1"));

            Should.Throw<ReservedOutputPathException>(
                () => scope.Write(directory.PathTo("books/page-2.png"), OutputFixtures.Document("page 2")));
        }

        directory.Read("books/page-2.png").ShouldBe("the workbook");
        directory.Read("books/page-1.png").ShouldBe("older page 1");
        Shell.RemoveFolderLink(link);
    }

    /// <summary>How many questions one whole set costs, with a workbook and a report to keep.</summary>
    private static int Asked(bool existing, int files, bool deep, bool numbered = true)
    {
        using var directory = new OutputDirectory();
        string folder = directory.PathTo(deep ? "a/b/c/d/e/f" : "a");
        Directory.CreateDirectory(folder);
        string book = directory.Plant("book.xlsx", "the workbook");
        string[] pages = [.. Enumerable.Range(1, files).Select(page => Path.Combine(folder, $"page-{page}.png"))];
        foreach (string page in existing ? pages : [])
        {
            File.WriteAllText(page, "an older page");
        }

        var ask = new Questions();
        if (!numbered)
        {
            ask.Number = static (_, _) => null;
        }

        using var scope = new PartialOutputScope(null, TransientLockRetry.Default, ask);
        scope.Reserve(book, Input);
        scope.Reserve(directory.PathTo("report.json"), "the report");
        foreach (string page in pages)
        {
            scope.Write(page, OutputFixtures.Document("a page"));
        }

        scope.CommitAll();

        File.ReadAllText(pages[^1]).ShouldBe("a page");
        return ask.Count;
    }

    /// <summary>The file system, with its questions counted and its numbers replaced where a test asks.</summary>
    private sealed class Questions : FileSystemQuestions
    {
        internal int Count { get; private set; }

        internal Func<string, int, FileKey?>? Number { get; set; }

        internal override FileAttributes? AttributesOf(string fullPath)
        {
            Count++;
            return base.AttributesOf(fullPath);
        }

        internal override FileKey? KeyOf(string fullPath)
        {
            Count++;
            return Number is { } number ? number(fullPath, Count) : base.KeyOf(fullPath);
        }

        internal override string? TargetOf(string link)
        {
            Count++;
            return base.TargetOf(link);
        }

        internal override bool Exists(string fullPath)
        {
            Count++;
            return base.Exists(fullPath);
        }

        internal override bool RefusesReplacement(string fullPath, FileAttributes attributes)
        {
            Count++;
            return base.RefusesReplacement(fullPath, attributes);
        }
    }
}
