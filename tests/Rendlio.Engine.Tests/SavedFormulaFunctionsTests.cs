using System.Text.RegularExpressions;
using Rendlio.Ooxml;
using Rendlio.Recalc;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The reader of the workbook names the functions of FS-11 §2.4 itself, because it does not know the published profile.
/// This holds the two lists together.
/// </summary>
public sealed class SavedFormulaFunctionsTests
{
    [Fact]
    public void The_functions_named_at_their_cells_are_those_the_published_profile_excludes_and_the_clock()
    {
        string profile = File.ReadAllText(Path.Combine(RepoPaths.Root, "spec", "recalc-profile-v1.yaml"));
        string excluded = Regex.Match(profile, "^excludedByDesign:\r?\n((?:  .*\r?\n)+)", RegexOptions.Multiline).Groups[1].Value;
        string[] names = [.. Regex.Matches(excluded, "[A-Z]{3,}").Select(static match => match.Value)];

        names.ShouldAllBe(static name => RecalcProfile.Published.IsExcludedByDesign(name));
        SavedFormula.Functions.ShouldBe([.. names, "NOW", "TODAY"], ignoreOrder: true);
    }
}
