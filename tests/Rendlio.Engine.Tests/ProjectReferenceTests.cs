using System.Xml.Linq;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The projects that may see only what stands here. An emitter sees the IR and the report, never the
/// workbook (FS-00 §3 R1); the number formats, the IR and the report see no other project (FS-00 §4).
/// </summary>
/// <remarks>
/// Read from the project file and not from the built assembly: a reference that nothing uses yet
/// leaves no trace in the assembly. The PDF emitter's two are held beside its own tests.
/// </remarks>
public sealed class ProjectReferenceTests
{
    [Theory]
    [InlineData("Rendlio.Render.Png", "Rendlio.Ir", "Rendlio.Report")]
    [InlineData("Rendlio.NumberFormats")]
    [InlineData("Rendlio.Ir")]
    [InlineData("Rendlio.Report")]
    public void The_project_refers_to_these_and_to_no_other(string project, params string[] expected)
    {
        IEnumerable<string> declared = XDocument
            .Load(Path.Combine(RepoPaths.Root, "src", project, project + ".csproj"))
            .Descendants()
            .Where(static element => element.Name.LocalName == "ProjectReference")
            .Select(static element => Path.GetFileNameWithoutExtension(
                ((string?)element.Attribute("Include") ?? string.Empty).Replace('\\', '/')))
            .Order(StringComparer.Ordinal);

        declared.ShouldBe(expected);
    }
}
