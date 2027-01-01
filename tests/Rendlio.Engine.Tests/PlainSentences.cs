using System.Reflection;
using System.Text.RegularExpressions;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// What a report says is said to a person who has the workbook and not our papers: no section of a
/// specification, no open question, no issue key and no milestone.
/// </summary>
internal static partial class PlainSentences
{
    /// <summary>A reference to a paper or a plan. An <c>M4</c> alone may be a cell.</summary>
    [GeneratedRegex(@"\b(FS|OPEN|ADR|RE|ENG)-[0-9]|\bOpen [0-9]|§|\b(until|at|from) M[0-9]\b|\bmilestone\b", RegexOptions.CultureInvariant)]
    internal static partial Regex Paper();

    /// <summary>Asserts it of every detail and every message of a report.</summary>
    internal static void ShouldHold(CompatibilityReport report)
    {
        foreach (string sentence in report.Features.Select(static entry => entry.Detail)
            .Concat(report.Warnings.Select(static warning => warning.Message))
            .OfType<string>())
        {
            Paper().IsMatch(sentence).ShouldBeFalse(sentence);
        }
    }

    /// <summary>Every constant text of the engine's own assemblies, with the name it has there.</summary>
    internal static IEnumerable<(string Name, string Text)> Constants() =>
        typeof(ConversionEngine).Assembly.GetReferencedAssemblies()
            .Where(static name => name.Name!.StartsWith("Rendlio.", StringComparison.Ordinal))
            .Select(Assembly.Load)
            .Append(typeof(ConversionEngine).Assembly)
            .SelectMany(static assembly => assembly.GetTypes())
            .SelectMany(static type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(static field => ($"{field.DeclaringType!.Name}.{field.Name}", (string)field.GetRawConstantValue()!));
}
