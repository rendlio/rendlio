namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §1 step 5b — the published name table, the three class targets, and the branch that reads a
/// face's own <c>OS/2</c> instead of asking the table anything.
/// </summary>
/// <remarks>
/// <para>
/// The rows are read out of <c>docs/FS/FS-06-fonts-text.md</c> rather than restated here, the way
/// <see cref="MetricSubstitutionTableTests"/> reads §3's. The table is a published list precisely so
/// that widening it is an FS edit and not a code edit; a test that restated it would agree with
/// itself about a row added for one workbook's convenience.
/// </para>
/// <para>
/// <b>The <c>OS/2</c> branch has exactly one door, and it is worth naming.</b> A family reaches step
/// 5b only when steps 1 to 4 all declined, and the only way a family can be PRESENT and still do
/// that is FS-06 §1's fsType gate: a source this conversion consulted offered faces carrying it, and
/// every one was refused for embedding. So the faces below are built restricted, which is not a
/// flourish — an installable face of the same family would be resolved at step 1 and step 5b would
/// never run.
/// </para>
/// </remarks>
public sealed class FamilyClassTableTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    /// <summary>The heading §1's step-5b block sits under.</summary>
    private const string SectionHeading = "## 1. Font resolution pipeline";

    /// <summary>The family every face in this file declares, which no bundled face carries.</summary>
    private const string ProbeFamily = "Rendlio Class Probe";

    /// <summary>The file the probe face is written as, in a fonts directory of its own.</summary>
    private const string ProbeFile = "probe.ttf";

    /// <summary><c>OS/2.sFamilyClass</c> for Oldstyle Serifs — class 1, subclass 0.</summary>
    private const int OldstyleSerifs = 0x0100;

    /// <summary><c>OS/2.sFamilyClass</c> for Sans Serif — class 8, subclass 0.</summary>
    private const int SansSerif = 0x0800;

    /// <summary><c>OS/2.sFamilyClass</c> for Scripts — class 10, which classifies nothing here.</summary>
    private const int Scripts = 0x0A00;

    /// <summary>
    /// Liberation Mono's own <c>panose</c>, the shape that makes the reading order matter: it
    /// declares <c>sFamilyClass</c> Sans Serif and <c>bProportion</c> 9 (Monospaced) at once, and
    /// only a rule that asks about pitch first gets it right.
    /// </summary>
    private static readonly byte[] MonospacedPanose = [2, 7, 4, 9, 2, 2, 5, 2, 4, 4];

    /// <summary>A Latin Text panose declaring a Cove serif and no opinion about pitch.</summary>
    private static readonly byte[] SerifPanose = [2, 4, 5, 3, 5, 4, 6, 3, 2, 4];

    /// <summary>A Latin Text panose declaring a Rounded sans — Carlito's own byte 1.</summary>
    private static readonly byte[] SansPanose = [2, 15, 5, 2, 2, 2, 4, 3, 2, 4];

    [Theory]
    [InlineData("Garamond", FontFamilyClass.Serif)]
    [InlineData("Cambria Math", FontFamilyClass.Serif)]
    [InlineData("Consolas", FontFamilyClass.Monospace)]
    [InlineData("Lucida Console", FontFamilyClass.Monospace)]
    public void The_name_table_sorts_the_families_FS_06_lists(string family, FontFamilyClass expected) =>
        FamilyClassTable.Instance.Classify(family).ShouldBe(expected, family);

    [Fact]
    public void The_table_is_exactly_the_families_FS_06_publishes()
    {
        // Both directions, the way §3's table is held: every family the FS lists is in the table and
        // every family in the table is in the FS. A family added in code for one workbook's
        // convenience is the failure this catches, and it is the one FS-06's hard rule is about.
        (string[] serif, string[] mono) = DocumentedFamilies();

        // Self-check first: a heading rename or a change to the table's shape would leave the two
        // lists empty and every assertion below vacuous.
        serif.Length.ShouldBeGreaterThan(0, Fs06);
        mono.Length.ShouldBeGreaterThan(0, Fs06);

        Families(FontFamilyClass.Serif).ShouldBe(serif);
        Families(FontFamilyClass.Monospace).ShouldBe(mono);
        FamilyClassTable.Published.Select(static row => row.Class).Distinct()
            .ShouldBe([FontFamilyClass.Serif, FontFamilyClass.Monospace]);

        // Sans is the default and has no rows, which is what makes "a family in neither is sans" a
        // rule rather than a third list nobody maintains.
        FamilyClassTable.Published.ShouldNotContain(row => row.Class == FontFamilyClass.Sans);
    }

    [Theory]
    [InlineData("Tw Cen MT")]
    [InlineData("Rendlio Absent")]
    [InlineData("garamond light")]
    [InlineData("Consolas Mono")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_family_the_table_does_not_carry_declines(string family)
    {
        // The exactness rule, stated the way §3 states its own: no prefix matching and no token
        // heuristic, so "Consolas Mono" is not "Consolas" any more than "Calibri Light" is Calibri.
        // Tw Cen MT is the one that matters — a geometric sans whose name reads like a serif's, and
        // the reason the table is a list rather than a guess.
        FamilyClassTable.Instance.Classify(family).ShouldBeNull(family);
    }

    [Fact]
    public void The_comparison_is_trimmed_and_case_insensitive_like_section_3s()
    {
        FamilyClassTable.Instance.Classify("GARAMOND").ShouldBe(FontFamilyClass.Serif);
        FamilyClassTable.Instance.Classify("  consolas\t").ShouldBe(FontFamilyClass.Monospace);
        FamilyClassTable.Instance.Classify("LucidaConsole").ShouldBeNull("the trim does not reach inside");
    }

    [Fact]
    public void A_null_family_is_the_callers_defect() =>
        Should.Throw<ArgumentNullException>(() => FamilyClassTable.Instance.Classify(null!));

    [Theory]
    [InlineData(FontFamilyClass.Serif, "Liberation Serif")]
    [InlineData(FontFamilyClass.Monospace, "Liberation Mono")]
    [InlineData(FontFamilyClass.Sans, "Carlito")]
    public void Each_class_targets_a_family_FS_06_section_2_bundles(FontFamilyClass klass, string family)
    {
        FamilyClassTable.TargetFamily(klass).ShouldBe(family);

        // And the target has to be reachable through step 3, or 5b would fall to step 6 in silence
        // — the same obligation §3's rows carry, for the same reason.
        BundledFonts.Faces.Any(face => string.Equals(face.Family, family, StringComparison.Ordinal))
            .ShouldBeTrue(family);
    }

    [Fact]
    public void An_unknown_class_is_refused_rather_than_defaulted() =>
        Should.Throw<ArgumentOutOfRangeException>(() => FamilyClassTable.TargetFamily((FontFamilyClass)99));

    [Theory]
    [InlineData(OldstyleSerifs, null, "Liberation Serif")]
    [InlineData(SansSerif, null, "Carlito")]
    [InlineData(SansSerif, nameof(MonospacedPanose), "Liberation Mono")]
    [InlineData(0, nameof(SerifPanose), "Liberation Serif")]
    [InlineData(0, nameof(SansPanose), "Carlito")]
    [InlineData(Scripts, null, "Carlito")]
    public void A_refused_face_classifies_the_family_the_name_table_never_heard_of(
        int familyClass,
        string? panose,
        string expected)
    {
        // Step 5b's first signal, and the only one that describes the family the workbook actually
        // named. The probe family is in no table and in no bundled set, so with the face absent it
        // would be sans; what these rows show is the face's own OS/2 overruling that default.
        //
        // Row 3 is the load-bearing one and it is Liberation Mono's own bytes: sFamilyClass says
        // Sans Serif and panose says Monospaced, because sFamilyClass has no monospace class to
        // say it with. Only a rule that asks about pitch BEFORE sFamilyClass gets a fixed-pitch
        // family onto a fixed-pitch face; asking in the other order would put a table of figures
        // into a proportional sans and look entirely reasonable doing it.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(ProbeFile, Probe(familyClass, Panose(panose)));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(ProbeFamily);

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.UsedFamily.ShouldBe(expected);

        // The face was found and refused, which is the one door into this branch — asserted so the
        // row cannot pass because the directory was empty.
        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldBe([ProbeFamily]);
    }

    [Fact]
    public void A_faces_own_OS2_outranks_the_name_table()
    {
        // The order between step 5b's two signals, on the one family where they can disagree: the
        // FS's table calls Consolas monospaced, and a Consolas-named face declaring itself a serif
        // is answered as a serif. A face carrying the requested family describes it better than a
        // list of names can, which is why the order is that way round and not the other.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(ProbeFile, Probe(OldstyleSerifs, null, "Consolas"));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        FamilyClassTable.Instance.Classify("Consolas").ShouldBe(FontFamilyClass.Monospace);
        run.Resolve("Consolas").UsedFamily.ShouldBe("Liberation Serif");

        // And with no face to read, the table answers and the same request is monospaced.
        new ResolverRun(TestOptions.Default).Resolve("Consolas").UsedFamily.ShouldBe("Liberation Mono");
    }

    [Fact]
    public void A_face_the_options_declined_classifies_nothing()
    {
        // FS-00 §3 R4, at the one place step 5b could have broken it. The platform offers a serif
        // face carrying the requested family; --use-system-fonts is off, so the conversion may not
        // USE it — and it may not read it to classify a name either, or two boxes with different
        // fonts installed would produce two different PDFs from one workbook. The enumeration count
        // is the assertion that makes that checkable rather than asserted.
        FakeSystemFontSource platform = new FakeSystemFontSource()
            .WithBytes(ProbeFile, Probe(OldstyleSerifs, null, ProbeFamily, restricted: false));

        var off = new ResolverRun(TestOptions.Default with { SystemFonts = platform });

        off.Resolve(ProbeFamily).UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        platform.Enumerations.ShouldBe(0);

        // The control: behind the flag the same face is not merely classified, it is USED — so the
        // row above is about the flag and not about a face this test failed to build.
        var on = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        on.Resolve(ProbeFamily).Source.ShouldBe(FontSource.System);
    }

    [Fact]
    public void The_table_is_what_a_conversion_gets_unless_it_says_otherwise()
    {
        // FS-06 §1 lists step 5b as a step of the pipeline, not as an option — so a host that wires
        // nothing still gets the published table, and NoFamilyClassNames is the deliberate opt-out.
        new FontResolverOptions().FamilyClasses.ShouldBeSameAs(FamilyClassTable.Instance);
        TestOptions.Default.FamilyClasses.ShouldBeSameAs(FamilyClassTable.Instance);
        NoFamilyClassNames.Instance.Classify("Garamond").ShouldBeNull();
    }

    /// <summary>The table's families of one class, in the order it publishes them.</summary>
    /// <param name="klass">The class.</param>
    /// <returns>The families.</returns>
    private static string[] Families(FontFamilyClass klass) =>
    [
        .. FamilyClassTable.Published
            .Where(row => row.Class == klass)
            .SelectMany(static row => row.RequestedFamilies),
    ];

    /// <summary>One of this class's panose constants, by name — <c>[InlineData]</c> takes no arrays.</summary>
    /// <param name="name">The constant's name, or null for a face carrying no panose.</param>
    /// <returns>The bytes.</returns>
    private static byte[]? Panose(string? name) => name switch
    {
        nameof(MonospacedPanose) => MonospacedPanose,
        nameof(SerifPanose) => SerifPanose,
        nameof(SansPanose) => SansPanose,
        null => null,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    /// <summary>A face declaring one family and one classification, restricted for embedding.</summary>
    /// <param name="familyClass">The whole <c>sFamilyClass</c> int16.</param>
    /// <param name="panose">The ten panose bytes, or null for an all-zero one.</param>
    /// <param name="family">The family it names.</param>
    /// <param name="restricted">
    /// Whether the fsType gate refuses it. True by default, because a face step 1 could USE would
    /// be resolved there and step 5b would never see the request.
    /// </param>
    /// <returns>The font file.</returns>
    private static byte[] Probe(
        int familyClass,
        byte[]? panose,
        string family = ProbeFamily,
        bool restricted = true) =>
        TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, family),
                TextFixtures.WindowsName(16, family)),
            fsType: restricted ? TextFixtures.FsTypeRestricted : TextFixtures.FsTypeInstallable,
            familyClass: familyClass,
            panose: panose);

    /// <summary>FS-06 §1 step 5b's name table, as the FS prints it.</summary>
    /// <returns>The serif families and the monospace ones, in the FS's own order.</returns>
    private static (string[] Serif, string[] Monospace) DocumentedFamilies()
    {
        string markdown = TextRepoPaths.Doc(Fs06);
        int start = markdown.IndexOf(SectionHeading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, SectionHeading);

        int end = markdown.IndexOf("\n## ", start + SectionHeading.Length, StringComparison.Ordinal);
        string section = end < 0 ? markdown[start..] : markdown[start..end];

        List<string> serif = [];
        List<string> monospace = [];
        foreach (string line in section.Split('\n'))
        {
            string[] cells = line.Split('|');
            if (cells.Length != 4)
            {
                continue;
            }

            // The class→target table has three cells too; it is told apart by its second column
            // naming a bundled family rather than a comma-separated list of requested ones.
            List<string>? into = cells[1].Trim() switch
            {
                "serif" => serif,
                "monospace" => monospace,
                _ => null,
            };

            if (into is null || cells[2].Contains("Liberation", StringComparison.Ordinal))
            {
                continue;
            }

            into.AddRange(cells[2].Split(',').Select(static family => family.Trim()));
        }

        return ([.. serif], [.. monospace]);
    }
}
