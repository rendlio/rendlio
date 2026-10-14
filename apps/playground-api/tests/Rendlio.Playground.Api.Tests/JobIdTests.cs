using System.Globalization;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The job identifier grammar: a lowercase hyphenated GUID, and nothing else.
/// </summary>
/// <remarks>
/// Worth enumerating because the near-misses are the point. Every rejected value below is one that
/// <see cref="Guid.TryParse(string, out Guid)"/> would accept, and each one would address a blob
/// path that either does not exist or is not the one the caller meant.
/// </remarks>
public sealed class JobIdTests
{
    [Theory]
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("ffffffff-ffff-ffff-ffff-ffffffffffff")]
    public void The_canonical_lowercase_hyphenated_form_is_accepted(string jobId)
    {
        JobId.IsWellFormed(jobId).ShouldBeTrue();
    }

    [Theory]
    [InlineData("2F681B04-1c0e-4b41-9c3d-6a1f5e7d8a90")]   // upper-case hex — a blob name is case-sensitive
    [InlineData("2f681b041c0e4b419c3d6a1f5e7d8a90")]       // "N" format, no hyphens
    [InlineData("{2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90}")] // "B" format, braces
    [InlineData("(2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90)")] // "P" format, parentheses
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a9")]    // one short
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a900")]  // one long
    [InlineData("2f681b04+1c0e-4b41-9c3d-6a1f5e7d8a90")]   // a separator that is not a hyphen
    [InlineData("2f681b0-41c0e-4b41-9c3d-6a1f5e7d8a90")]   // right length, hyphens in the wrong places
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8ag0")]   // 'g' is not hex
    [InlineData("2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a9 ")]   // trailing space
    [InlineData(" 2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90")]  // leading space
    [InlineData("../../uploads/in.xlsx")]
    [InlineData("")]
    [InlineData(null)]
    public void Everything_else_is_refused(string? jobId)
    {
        JobId.IsWellFormed(jobId).ShouldBeFalse();
    }

    [Fact]
    public void A_non_ascii_digit_is_not_a_digit()
    {
        // char.IsDigit is Unicode-aware and would call U+0660 (ARABIC-INDIC DIGIT ZERO) a digit.
        // A blob path built from one is not the path the service issued, so the grammar is ASCII
        // ranges rather than the framework's predicates.
        JobId.IsWellFormed("٠f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90").ShouldBeFalse();
    }

    [Fact]
    public void The_canonical_form_is_thirty_six_characters()
    {
        JobId.Length.ShouldBe(36);
        Guid.Empty.ToString("D", CultureInfo.InvariantCulture).Length.ShouldBe(JobId.Length);
    }

    [Fact]
    public void Every_identifier_the_ladder_can_issue_is_accepted()
    {
        // The "D" format is what the POST ladder hands a caller, so the grammar has to admit all of
        // it and not merely the examples above. Enumerated rather than sampled with Guid.NewGuid:
        // a random case that failed would not be reproducible, and 256 byte values cover every hex
        // digit in every position anyway.
        for (int value = 0; value < 256; value++)
        {
            byte[] bytes = new byte[16];
            Array.Fill(bytes, (byte)value);

            string issued = new Guid(bytes).ToString("D", CultureInfo.InvariantCulture);

            JobId.IsWellFormed(issued).ShouldBeTrue(issued);
        }
    }
}
