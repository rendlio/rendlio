namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>docs/public/warning-codes.md</c> is the one public list of warning codes, and it says what the code says.
/// It is written again with <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </summary>
public sealed class PublicWarningCodesTests
{
    public static TheoryData<string> Codes => [.. EngineWarnings.Messages.Definitions.Select(static definition => definition.Code)];

    [Fact]
    public void The_public_list_holds_every_code_and_is_rewritten_only_when_asked()
    {
        string list = PublicWarningCodes.Write();
        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            File.WriteAllText(PublicWarningCodes.Path, list);
        }

        File.ReadAllText(PublicWarningCodes.Path).ShouldBe(list);
    }

    /// <summary>The message in the list is the one the program writes.</summary>
    [Theory]
    [MemberData(nameof(Codes))]
    public void The_list_gives_a_code_the_message_it_has_in_the_program(string code)
    {
        string template = EngineWarnings.Messages.Definitions.Single(definition => definition.Code == code).Template;

        PublicWarningCodes.Counted(PublicWarningCodes.Row(code).Message).ShouldBe(template);
    }
}
