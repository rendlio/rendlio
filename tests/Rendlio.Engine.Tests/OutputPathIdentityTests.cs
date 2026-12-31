namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-10 §2, "A run never writes over its input", at its source: two paths are one place when the
/// operating system says that they lead to one file, whatever they look like.
/// </summary>
public sealed class OutputPathIdentityTests : IDisposable
{
    private readonly OutputDirectory _directory = new();
    private readonly string _book;

    public OutputPathIdentityTests()
    {
        _book = _directory.Plant("Book.xlsx", "the workbook");
    }

    public void Dispose() => _directory.Dispose();

    /// <summary>Ways to write a path that need no link, no share and no drive of their own.</summary>
    public static TheoryData<string> WindowsSpellings =>
    [
        @"\\?\", @"\\.\", @"\??\", "//?/", @"\\?\GLOBALROOT\??\", "volume", "forward slashes", "dot segments",
        "trailing dot", "trailing spaces", "::$DATA", ":a stream",
    ];

    [Theory]
    [MemberData(nameof(WindowsSpellings))]
    public void Every_spelling_of_an_existing_file_is_that_file(string spelling)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string spelled = Spell(_book, spelling);

        OutputPathIdentity.Same(spelled, _book).ShouldBeTrue(spelled);
        OutputPathIdentity.Same(_book, spelled).ShouldBeTrue(spelled);
        OutputPathIdentity.WouldReplace(spelled, _book).ShouldBeTrue(spelled);
    }

    [Theory]
    [MemberData(nameof(WindowsSpellings))]
    public void Every_spelling_of_a_name_that_does_not_exist_yet_is_that_name(string spelling)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string plain = _directory.PathTo("out.pdf");
        string spelled = Spell(plain, spelling);

        OutputPathIdentity.Same(spelled, plain).ShouldBeTrue(spelled);
        OutputPathIdentity.Same(spelled, _directory.PathTo("other.pdf")).ShouldBeFalse(spelled);
        OutputPathIdentity.Same(spelled, _book).ShouldBeFalse(spelled);
    }

    [Theory]
    [InlineData(@"\\?\")]
    [InlineData(@"\\.\")]
    [InlineData("volume")]
    public void The_temp_name_of_an_output_is_compared_the_same_way(string spelling)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string leftover = _directory.Plant("out.pdf" + PartialOutputScope.PartialSuffix, "a workbook");

        OutputPathIdentity.WouldReplace(Spell(_directory.PathTo("out.pdf"), spelling), leftover).ShouldBeTrue();
        OutputPathIdentity.WouldReplace(_directory.PathTo("out.pdf."), leftover).ShouldBeTrue();
    }

    [Fact]
    public void A_substituted_drive_is_the_folder_it_stands_for()
    {
        if (!OperatingSystem.IsWindows() || SubstitutedDrive(_directory.FullPath) is not { } drive)
        {
            return;
        }

        try
        {
            OutputPathIdentity.Same(drive + @"\Book.xlsx", _book).ShouldBeTrue();
            OutputPathIdentity.Same(drive + @"\out.pdf", _directory.PathTo("out.pdf")).ShouldBeTrue();
            OutputPathIdentity.Same(drive + @"\out.pdf", _book).ShouldBeFalse();
        }
        finally
        {
            Shell.Command("subst", drive, "/d");
        }
    }

    [Fact]
    public void A_share_of_this_machine_is_the_folder_it_shares()
    {
        string shared = @"\\localhost\" + _directory.FullPath.Replace(':', '$');
        if (!OperatingSystem.IsWindows() || !Directory.Exists(shared))
        {
            // The administrative shares answer to administrators only, and not everywhere.
            return;
        }

        OutputPathIdentity.Same(Path.Combine(shared, "Book.xlsx"), _book).ShouldBeTrue();
        OutputPathIdentity.Same(Path.Combine(shared, "out.pdf"), _directory.PathTo("out.pdf")).ShouldBeTrue();
        OutputPathIdentity.Same(@"\\?\UNC\" + shared[2..] + @"\Book.xlsx", _book).ShouldBeTrue();
        OutputPathIdentity.Same(Path.Combine(shared, "out.pdf"), _book).ShouldBeFalse();
    }

    [Fact]
    public void A_short_name_is_the_long_one()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // The name Windows gives the second file of a pair like this, on a volume that still makes
        // short names. On any other it is a name nothing has, and that must be a different file.
        string workbook = _directory.Plant("a long workbook name.xlsx", "the workbook");
        string shortened = _directory.PathTo("ALONGW~1.XLS");

        OutputPathIdentity.Same(shortened, workbook).ShouldBe(File.Exists(shortened));
    }

    [Fact]
    public void A_junction_leads_to_the_files_behind_it()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string junction = _directory.PathTo("junction");
        Shell.Command("mklink", "/J", junction, _directory.FullPath);
        try
        {
            OutputPathIdentity.Same(Path.Combine(junction, "Book.xlsx"), _book).ShouldBeTrue();
            OutputPathIdentity.Same(@"\\?\" + Path.Combine(junction, "out.pdf"), _directory.PathTo("out.pdf"))
                .ShouldBeTrue();
            OutputPathIdentity.Same(junction, _directory.FullPath).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    [Fact]
    public void A_symbolic_link_leads_to_its_target_whether_or_not_that_exists()
    {
        string toBook = _directory.PathTo("link.xlsx");
        string toNothing = _directory.PathTo("dangling.pdf");
        string toFolder = _directory.PathTo("here");
        try
        {
            File.CreateSymbolicLink(toBook, _book);
            File.CreateSymbolicLink(toNothing, "out.pdf");
            Directory.CreateSymbolicLink(toFolder, _directory.FullPath);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            // Windows gives this right to administrators and to developer mode.
            return;
        }

        OutputPathIdentity.Same(toBook, _book).ShouldBeTrue();
        OutputPathIdentity.Same(toNothing, _directory.PathTo("out.pdf")).ShouldBeTrue();
        OutputPathIdentity.Same(toNothing, _book).ShouldBeFalse();
        OutputPathIdentity.Same(Path.Combine(toFolder, "Book.xlsx"), _book).ShouldBeTrue();
        OutputPathIdentity.Same(Path.Combine(toFolder, "new", "out.pdf"), _directory.PathTo("new/out.pdf"))
            .ShouldBeTrue();
    }

    [Fact]
    public void A_second_hard_link_is_the_same_file()
    {
        // Nothing would be lost through it, and it is refused all the same: the decision and the
        // reasons are on OutputPathIdentity.
        string second = _directory.PathTo("second.xlsx");
        Shell.HardLink(_book, second);

        OutputPathIdentity.Same(second, _book).ShouldBeTrue();
        OutputPathIdentity.WouldReplace(second, _book).ShouldBeTrue();
    }

    [Fact]
    public void A_file_another_program_holds_is_still_recognised()
    {
        using FileStream held = new(_book, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        OutputPathIdentity.Same(_book, _directory.PathTo("./Book.xlsx")).ShouldBeTrue();
        if (OperatingSystem.IsWindows())
        {
            OutputPathIdentity.Same(@"\\?\" + _book, _book).ShouldBeTrue();
        }
    }

    [Fact]
    public void Two_files_with_the_same_bytes_are_two_files()
    {
        string copy = _directory.Plant("Copy.xlsx", "the workbook");

        OutputPathIdentity.Same(copy, _book).ShouldBeFalse();
        OutputPathIdentity.WouldReplace(copy, _book).ShouldBeFalse();
    }

    [Fact]
    public void Case_is_the_volumes_to_decide_when_the_file_is_there_and_ignored_when_neither_is()
    {
        // FS-12 §10: refusing a pair that differs only in case costs a second command.
        OutputPathIdentity.Same(_directory.PathTo("out.pdf"), _directory.PathTo("OUT.PDF")).ShouldBeTrue();

        // A volume that keeps the two apart has already said that this one is not there.
        string otherCase = _directory.PathTo("BOOK.xlsx");
        OutputPathIdentity.Same(otherCase, _book).ShouldBe(File.Exists(otherCase));
    }

    [Fact]
    public void Two_folders_are_told_apart()
    {
        _directory.PlantDirectory("a");
        _directory.PlantDirectory("b");

        OutputPathIdentity.Same(_directory.PathTo("a/out.pdf"), _directory.PathTo("b/out.pdf")).ShouldBeFalse();
        OutputPathIdentity.Same(_directory.PathTo("a/x/out.pdf"), _directory.PathTo("a/out.pdf")).ShouldBeFalse();
        OutputPathIdentity.Same(_directory.PathTo("a/x/out.pdf"), _directory.PathTo("a/X/out.pdf")).ShouldBeTrue();
    }

    [Fact]
    public void Without_an_answer_from_the_system_the_text_is_compared()
    {
        // From the other end than the substituted drives, so that none of them comes and goes here.
        if (!OperatingSystem.IsWindows() || FreeDrives().LastOrDefault() is not { } drive)
        {
            return;
        }

        // No such drive, so there is no folder to ask about. FS-10 §2 still has to have an answer.
        string plain = drive + @"\reports\Book.xlsx";

        NativeFile.KeyOf(plain).ShouldBeNull();
        OutputPathIdentity.Same(@"\\?\" + plain, plain).ShouldBeTrue();
        OutputPathIdentity.Same(@"\\.\" + plain, plain.ToUpperInvariant()).ShouldBeTrue();
        OutputPathIdentity.Same(@"\\?\" + drive + @"\reports\other.xlsx", plain).ShouldBeFalse();
        OutputPathIdentity.Same(plain, _book).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a\0b")]
    [InlineData(@"\\?\")]
    [InlineData(@"\\.\")]
    [InlineData(@"\\?\Volume{0}\x")]
    [InlineData(@"\\?\UNC\")]
    [InlineData(@"\\nowhere")]
    [InlineData("a:b:c")]
    [InlineData(":")]
    [InlineData("nul")]
    [InlineData("<>|*?")]
    [InlineData("/")]
    [InlineData("~/x")]
    public void A_path_that_cannot_be_one_is_no_file_and_no_crash(string odd)
    {
        OutputPathIdentity.Same(odd, _book).ShouldBeFalse();
        OutputPathIdentity.Same(_book, odd).ShouldBeFalse();
        OutputPathIdentity.WouldReplace(odd, _book).ShouldBeFalse();
    }

    [Fact]
    public void A_path_longer_than_Windows_takes_without_a_prefix_is_still_asked_about()
    {
        string folder = _directory.PathTo(Path.Combine(new string('a', 120), new string('b', 120)));
        Directory.CreateDirectory(folder);
        string book = Path.Combine(folder, "Book.xlsx");
        File.WriteAllText(book, "the workbook");

        NativeFile.KeyOf(book).ShouldNotBeNull();
        NativeFile.KeyOf(book).ShouldNotBe(NativeFile.KeyOf(_book));
        OutputPathIdentity.Same(book, Path.Combine(folder, ".", "Book.xlsx")).ShouldBeTrue();
        if (OperatingSystem.IsWindows())
        {
            OutputPathIdentity.Same(@"\\?\" + book, book).ShouldBeTrue();
        }
    }

    [Fact]
    public void The_system_numbers_files_here()
    {
        // The rest of this class would pass by the text alone on a machine where this returned null
        // for everything, so the platforms the suite runs on say that it does not.
        FileKey? book = NativeFile.KeyOf(_book);

        book.ShouldNotBeNull();
        NativeFile.KeyOf(_book).ShouldBe(book);
        NativeFile.KeyOf(_directory.FullPath).ShouldNotBeNull().Volume.ShouldBe(book.Value.Volume);
        NativeFile.KeyOf(_directory.PathTo("nothing")).ShouldBeNull();
    }

    private static string Spell(string path, string spelling) => spelling switch
    {
        "//?/" => "//?/" + path.Replace('\\', '/'),
        "volume" => Volume(path[..2]) + path[3..],
        "forward slashes" => path.Replace('\\', '/'),
        "dot segments" => Path.Combine(Path.GetDirectoryName(path)!, "x", "..", ".", Path.GetFileName(path)),
        "trailing dot" => path + ".",
        "trailing spaces" => path + "  ",
        "::$DATA" or ":a stream" => path + spelling,
        _ => spelling + path,
    };

    /// <summary><c>\\?\Volume{…}\</c> for a drive such as <c>C:</c>.</summary>
    private static string Volume(string drive) => Shell.Command("mountvol", drive + @"\", "/L").Trim();

    /// <summary>
    /// Gives a folder a drive letter and returns it. A letter belongs to the whole computer, and these tests
    /// run on two frameworks at once, so they take turns: of two <c>subst</c> at the same moment both can
    /// succeed, and the letter is then the later folder. When something else took a letter, the next is tried.
    /// </summary>
    private static string? SubstitutedDrive(string folder)
    {
        using var turn = new Mutex(initiallyOwned: false, @"Global\rendlio-tests-subst");
        try
        {
            turn.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // The run that had it is gone, and it is ours.
        }

        try
        {
            foreach (string drive in FreeDrives())
            {
                try
                {
                    Shell.Command("subst", drive, folder);
                    return drive;
                }
                catch (ShouldAssertException)
                {
                    // Taken since the list was made.
                }
            }

            return null;
        }
        finally
        {
            turn.ReleaseMutex();
        }
    }

    private static string[] FreeDrives()
    {
        string[] taken = [.. Directory.GetLogicalDrives().Select(static drive => drive[..2].ToUpperInvariant())];
        return [.. "WVUTSRQPONM".Select(static letter => $"{letter}:").Where(drive => !taken.Contains(drive))];
    }
}
