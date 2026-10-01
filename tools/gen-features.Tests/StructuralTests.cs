using Rendlio.Tools.GenFeatures;

namespace GenFeatures.Tests;

/// <summary>AT-07, AT-08 — the structural invariants and their exact messages (§7).</summary>
public sealed class StructuralTests
{
    [Fact]
    public void AT07_identifier_collisions_abort_generation()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-CHT-pie-3d, area: CHT, title: "pie 3d a", milestone: M1, fs: FS-05 }
              - { id: F-CHT-pie3d,  area: CHT, title: "pie 3d b", milestone: M1, fs: FS-05 }
            """);

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(
            "GEN011: 'F-CHT-pie-3d' and 'F-CHT-pie3d' both generate C# identifier 'F_CHT_Pie3d' — rename one slug");
        repo.Exists(TestRepo.GeneratedRelativePath).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(StructuralCases))]
    public void AT08_structural_errors_report_their_exact_message(string yaml, string expectedFinding)
    {
        using var repo = TestRepo.WithRegistry(yaml);

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(1);
        run.Findings.ShouldContain(expectedFinding);
        repo.Exists(TestRepo.GeneratedRelativePath).ShouldBeFalse();
    }

    [Fact]
    public void AT08_unparseable_yaml_is_exit_two()
    {
        using var repo = TestRepo.WithRegistry("version: 1\nfeatures: [ { id: F-LAY-fit, ");

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(2);
        run.Findings.ShouldHaveSingleItem();
        run.Findings[0].ShouldStartWith("GEN002: spec/features.yaml:");
        run.Findings[0].ShouldContain("invalid YAML: ");
    }

    [Fact]
    public void AT08_every_finding_is_reported_rather_than_the_first()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 2
            features:
              - { id: F-LAY-fit, area: PDF, title: "fit", milestone: M9, fs: FS-3 }
            """);

        ToolRun run = repo.Run();

        run.ExitCode.ShouldBe(1);
        run.Findings.Select(static f => f[..6]).ShouldBe(["GEN003", "GEN007", "GEN008", "GEN009"], ignoreOrder: true);
    }

    [Fact]
    public void Findings_are_sorted_by_file_then_line_then_code()
    {
        using var repo = TestRepo.WithRegistry(
            """
            version: 1
            features:
              - { id: F-LAY-fit,  area: LAY, title: "fit", milestone: M9, fs: FS-03 }
              - { id: F-PDF-a2b,  area: PDF, title: "a2b", milestone: M1, fs: FS-7 }
            """);

        ToolRun run = repo.Run();

        run.Findings.Length.ShouldBe(2);
        run.Findings[0].ShouldStartWith("GEN008: spec/features.yaml:3:");
        run.Findings[1].ShouldStartWith("GEN009: spec/features.yaml:4:");
    }

    // AT-18 — GEN001 is the only structural code AT-08 does not cover: it fires on an I/O
    // failure rather than on file content, so it needs a real unreadable path. A directory
    // where the registry should be is the one trigger both Windows and Linux agree on
    // (EISDIR and the Win32 access denial both surface as UnauthorizedAccessException).
    [Fact]
    public void AT18_an_unreadable_registry_is_GEN001_and_marks_the_input_unreadable()
    {
        using var repo = TestRepo.Create();
        repo.CreateDirectory("spec/features.yaml");

        RegistryLoader.Result loaded = RegistryLoader.Load(repo.Root);

        loaded.Unreadable.ShouldBeTrue();
        loaded.Registry.ShouldBeNull();
        Finding finding = loaded.Findings.ShouldHaveSingleItem();
        finding.Code.ShouldBe("GEN001");
        finding.Text.ShouldStartWith("GEN001: cannot read spec/features.yaml: ");
    }

    // The Unreadable flag is what separates exit 2 from exit 1 (Program.Dispatch), so the
    // mapping is asserted rather than assumed: GEN002 already pins the yaml half of exit 2,
    // this pins that GEN001 is not silently downgraded to an ordinary finding.
    [Fact]
    public void AT18_a_directory_at_the_registry_path_never_reports_success()
    {
        using var repo = TestRepo.Create();
        repo.CreateDirectory("spec/features.yaml");

        ToolRun run = repo.Run("check");

        run.ExitCode.ShouldNotBe(0);
        run.Stdout.ShouldBeEmpty();
        repo.Exists(TestRepo.GeneratedRelativePath).ShouldBeFalse();
    }

    public static TheoryData<string, string> StructuralCases()
    {
        const string Ok = """- { id: F-LAY-fit, area: LAY, title: "fit", milestone: M1, fs: FS-03 }""";
        var data = new TheoryData<string, string>
        {
            // GEN003 — unsupported version.
            {
                $"version: 2\nfeatures:\n  {Ok}\n",
                "GEN003: spec/features.yaml: version 2 is unsupported (this tool implements version 1)"
            },

            // GEN004 — missing required field, reported at the entry's line.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, milestone: M1, fs: FS-03 }\n",
                "GEN004: spec/features.yaml:3: entry 'F-LAY-fit' is missing required field 'title'"
            },

            // GEN004 — the whole features list absent.
            {
                "version: 1\n",
                "GEN004: spec/features.yaml:1: entry '#0' is missing required field 'features'"
            },

            // GEN005 — unknown field.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-03, owner: e4 }\n",
                "GEN005: spec/features.yaml:3: entry 'F-LAY-fit' has unknown field 'owner' "
                    + "(allowed: id, area, title, milestone, fs, fixtures, scope)"
            },

            // GEN006 — id shape (unknown area segment).
            {
                "version: 1\nfeatures:\n  - { id: F-WAT-fit, area: WAT, title: \"fit\", milestone: M1, fs: FS-03 }\n",
                "GEN006: spec/features.yaml:3: id 'F-WAT-fit' is not F-<AREA>-<slug> "
                    + "(AREA one of PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC; "
                    + "slug kebab-case a-z0-9; max 64 chars)"
            },

            // GEN006 — id shape (double hyphen in the slug).
            {
                "version: 1\nfeatures:\n  - { id: F-LAY--fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-03 }\n",
                "GEN006: spec/features.yaml:3: id 'F-LAY--fit' is not F-<AREA>-<slug> "
                    + "(AREA one of PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC; "
                    + "slug kebab-case a-z0-9; max 64 chars)"
            },

            // GEN007 — area contradicts the id.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: PDF, title: \"fit\", milestone: M1, fs: FS-03 }\n",
                "GEN007: spec/features.yaml:3: 'F-LAY-fit': area 'PDF' contradicts the id's area segment 'LAY'"
            },

            // GEN008 — milestone token.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M3, fs: FS-03 }\n",
                "GEN008: spec/features.yaml:3: 'F-LAY-fit': milestone 'M3' is not one of M1, M1S, M2, M4, M5, M6, OUT"
            },

            // GEN009 — fs token.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-3 }\n",
                "GEN009: spec/features.yaml:3: 'F-LAY-fit': fs 'FS-3' must match FS-NN (two digits)"
            },

            // GEN010 — duplicate id, naming the first definition's line.
            {
                "version: 1\nfeatures:\n  " + Ok + "\n  " + Ok + "\n",
                "GEN010: spec/features.yaml:4: duplicate id 'F-LAY-fit' (first defined at line 3)"
            },

            // I10 compares ids case-insensitively, but I3 already forces a lower-case slug and
            // an upper-case area, so two *valid* ids can never differ by case alone: a case
            // variant is caught one check earlier, by GEN006.
            {
                "version: 1\nfeatures:\n  " + Ok
                    + "\n  - { id: F-LAY-FIT, area: LAY, title: \"fit\", milestone: M1, fs: FS-03 }\n",
                "GEN006: spec/features.yaml:4: id 'F-LAY-FIT' is not F-<AREA>-<slug> "
                    + "(AREA one of PARSE, STY, NUM, LAY, CF, CHT, IMG, TXT, PDF, PNG, REC, LIC, SEC; "
                    + "slug kebab-case a-z0-9; max 64 chars)"
            },

            // GEN012 — title too long.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \""
                    + new string('x', 121) + "\", milestone: M1, fs: FS-03 }\n",
                "GEN012: spec/features.yaml:3: 'F-LAY-fit': title must be non-empty, single-line "
                    + "and at most 120 characters"
            },

            // GEN012 — empty title.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"\", milestone: M1, fs: FS-03 }\n",
                "GEN012: spec/features.yaml:3: 'F-LAY-fit': title must be non-empty, single-line "
                    + "and at most 120 characters"
            },

            // GEN013 — fixture path shape.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-03, "
                    + "fixtures: [ lay/Fit_Basic ] }\n",
                "GEN013: spec/features.yaml:3: 'F-LAY-fit': fixture 'lay/Fit_Basic' must be "
                    + "<AREA>/<kebab-name> relative to spec/fixtures/"
            },

            // GEN013 — duplicate fixture within one entry.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-03, "
                    + "fixtures: [ LAY/fit-basic, LAY/fit-basic ] }\n",
                "GEN013: spec/features.yaml:3: 'F-LAY-fit': fixture 'LAY/fit-basic' must be "
                    + "<AREA>/<kebab-name> relative to spec/fixtures/"
            },

            // GEN014 — scope token.
            {
                "version: 1\nfeatures:\n  - { id: F-LAY-fit, area: LAY, title: \"fit\", milestone: M1, fs: FS-03, "
                    + "scope: playground }\n",
                "GEN014: spec/features.yaml:3: 'F-LAY-fit': scope 'playground' is not one of engine, service"
            },
        };

        return data;
    }
}
