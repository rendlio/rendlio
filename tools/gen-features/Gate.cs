namespace Rendlio.Tools.GenFeatures;

/// <summary>
/// The fixture-coverage gate (docs/FEATURE-REGISTRY-TOOLING.md §6.3). Gates are ordered
/// G1 &lt; G2 &lt; G4 &lt; G5 &lt; G6; G0 and G3 are not tokens because those gates add no
/// engine features (URS §2). <c>none</c> switches REG002 off entirely.
/// </summary>
internal static class Gate
{
    internal const string None = "none";

    internal const string GateFileRelativePath = "spec/gate.current";

    /// <summary>Valid gate tokens in ascending order.</summary>
    internal static readonly string[] Ordered = ["G1", "G2", "G4", "G5", "G6"];

    /// <summary>Milestone → the gate from which a fixture is required (§6.3).</summary>
    private static readonly Dictionary<string, string> RequiredFrom = new(StringComparer.Ordinal)
    {
        ["M1"] = "G1",
        ["M1S"] = "G1",
        ["OUT"] = "G1",
        ["M2"] = "G2",
        ["M4"] = "G4",
        ["M5"] = "G5",
        ["M6"] = "G6",
    };

    internal static bool IsValid(string token) =>
        string.Equals(token, None, StringComparison.Ordinal) || Ordered.Contains(token, StringComparer.Ordinal);

    /// <summary>
    /// True when a fixture is due for <paramref name="milestone"/> at
    /// <paramref name="gate"/> — i.e. the milestone's own gate is at or below it.
    /// </summary>
    internal static bool RequiresFixture(string milestone, string gate)
    {
        if (string.Equals(gate, None, StringComparison.Ordinal))
        {
            return false;
        }

        if (!RequiredFrom.TryGetValue(milestone, out string? due))
        {
            return false;
        }

        int dueIndex = Array.IndexOf(Ordered, due);
        int gateIndex = Array.IndexOf(Ordered, gate);
        return dueIndex >= 0 && gateIndex >= 0 && dueIndex <= gateIndex;
    }
}
