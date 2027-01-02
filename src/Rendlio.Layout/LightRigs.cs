using System.Collections.Frozen;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>How strong a light is in red, green and blue.</summary>
internal readonly record struct LightStrength(double R, double G, double B)
{
    public static implicit operator LightStrength(double grey) => new(grey, grey, grey);
}

/// <summary>One light of a rig.</summary>
/// <param name="X">Where it stands as seen from the face, a direction of length one: to the right,</param>
/// <param name="Y">down,</param>
/// <param name="Z">and towards the reader.</param>
/// <param name="Spread">What a dull face throws back of it.</param>
/// <param name="Shine">What a face throws back of it as a mirror does.</param>
internal readonly record struct RigLight(double X, double Y, double Z, LightStrength Spread, LightStrength Shine);

/// <summary>The lights of an <c>a:lightRig</c> whose <c>@dir</c> is <c>t</c> (FS-19 §6.1).</summary>
/// <param name="Everywhere">The light that reaches every face.</param>
/// <param name="Lights">The others.</param>
/// <remarks>
/// Measured: the numbers are the ones under which sloping faces come out in the colours that Excel prints them in. For each
/// rig those were a grey and a black face in five heights and 24 directions, and the mean error is between 0.3 and 3.4 of 255.
/// </remarks>
internal sealed record LightRigLights(LightStrength Everywhere, params RigLight[] Lights)
{
    private static readonly FrozenDictionary<LightRig, LightRigLights> Rigs = new Dictionary<LightRig, LightRigLights>
    {
        [LightRig.ThreePoint] = new(
            0.017,
            new(-0.282, -0.642, 0.714, 1.108, 0.333),
            new(0.266, 0.838, 0.476, 0.469, 0.139),
            new(-0.28, 0.565, -0.776, 0.982, 0.295)),
        [LightRig.Balanced] = new(
            0.133,
            new(0.766, 0.085, -0.637, 0.502, 0.14),
            new(-0.41, 0.525, 0.746, 1.037, 0.315),
            new(0.336, -0.941, 0.037, 0.982, 0.286)),
        [LightRig.Soft] = new(
            0.69,
            new(-0.239, 0.689, -0.685, -0.396, 0),
            new(0.243, -0.69, 0.682, 0.402, 0.229)),
        [LightRig.Harsh] = new(
            0.271,
            new(-0.673, 0.668, 0.317, 0.885, 0.261),
            new(-0.735, -0.594, 0.327, 0.866, 0.258)),
        [LightRig.Flood] = new(
            0.211,
            new(0.866, -0.023, 0.499, -0.084, 0.001),
            new(-0.969, -0.188, 0.16, 1.062, 0.323),
            new(0.108, -0.904, 0.413, 0.534, 0.15),
            new(-0.754, 0.584, 0.302, 0.974, 0.308)),
        [LightRig.Contrasting] = new(
            0.993,
            new(1, -0.01, 0, 0, 0.274),
            new(-1, -0.009, 0, 0, 0.274)),
        [LightRig.Morning] = new(
            new(-0.015, -0.009, -0.014),
            new(-0.743, 0.65, 0.158, new(0.648, 0.626, 0.578), new(0.188, 0.176, 0.158)),
            new(0.964, -0.195, -0.18, new(0.906, 0.832, 0.726), new(0.253, 0.236, 0.199)),
            new(-0.463, -0.288, 0.838, new(0.489, 0.475, 0.41), new(0, 0, 0.001)),
            new(-0.572, 0.713, 0.405, new(0.918, 0.876, 0.844), new(0.017, 0.02, 0.019))),
        [LightRig.Sunrise] = new(
            new(0.004, 0.006, -0.001),
            new(-0.742, 0.65, 0.165, new(0.636, 0.589, 0.492), new(0.185, 0.175, 0.148)),
            new(0.963, -0.202, -0.177, new(1.479, 1.285, 0.974), new(0.001, 0, 0)),
            new(-0.576, 0.713, 0.4, new(0.853, 0.748, 0.671), new(0.012, 0.014, 0.008)),
            new(-0.452, -0.3, 0.84, new(0.462, 0.458, 0.374), new(0.001, 0, 0))),
        [LightRig.Sunset] = new(
            new(-0.024, -0.027, -0.021),
            new(-0.744, 0.65, 0.156, new(0.659, 0.184, 0.178), new(0.186, 0.046, 0.045)),
            new(0.898, -0.4, -0.182, new(0.766, 0.703, 0.405), new(-0.002, 0, 0.001)),
            new(-0.372, 0.033, 0.928, new(0.5, 0.485, 0.353), new(0, -0.002, -0.001)),
            new(-0.564, 0.727, 0.391, new(0.795, 0.607, 0.5), new(0.017, 0.003, 0.002))),
        [LightRig.Chilly] = new(
            new(0.091, 0.094, 0.091),
            new(-0.717, 0.675, 0.173, new(0.395, 0.408, 0.433), new(0.089, 0.092, 0.092)),
            new(-0.192, -0.339, 0.921, new(0.476, 0.474, 0.482), 0.001),
            new(0.806, -0.564, -0.18, new(0.429, 0.464, 0.496), new(0.118, 0.131, 0.141)),
            new(-0.589, 0.689, 0.424, new(0.929, 0.914, 1.019), new(0.002, 0, 0.002))),
        [LightRig.Freezing] = new(
            new(0.029, 0.035, 0.056),
            new(-0.684, 0.679, 0.266, new(1.111, 1.126, 1.468), new(0.15, 0.161, 0.193)),
            new(0.966, -0.19, -0.177, new(0.909, 1.116, 1.264), new(0.258, 0.317, 0.364)),
            new(-0.413, -0.178, 0.893, new(0.382, 0.468, 0.469), new(0.001, -0.003, 0.002))),
        [LightRig.Flat] = new(
            new(0.998, 0.998, 0.999),
            new(-0.17, -0.953, 0.25, -0.003, 0.223),
            new(-0.735, 0.655, 0.176, new(0.008, 0.008, 0.007), 1.206),
            new(0.858, -0.012, -0.513, new(-0.001, 0.003, 0.008), new(0.575, 0.708, 0.811))),
        [LightRig.TwoPoint] = new(
            0.259,
            new(-0.406, 0.528, 0.746, 0.819, 0.252),
            new(0.225, -0.897, 0.381, 0.279, 0.081)),
        [LightRig.Glow] = new(
            1.031,
            new(1, -0.012, -0.025, 0.642, 0.19),
            new(-1, -0.002, -0.02, 0.937, 0.274)),
        [LightRig.BrightRoom] = new(
            1.53,
            new(0.972, -0.235, -0.013, 0.339, 0.002),
            new(-0.997, -0.072, -0.001, 1.097, -0.004),
            new(-0.196, 0.821, 0.536, -0.021, 0.289),
            new(-0.239, -0.173, 0.955, -0.538, -0.008)),
        [LightRig.LegacyFlat1] = new(
            0.588,
            new RigLight(0, 0, 1, 0.865, 0.176)),
        [LightRig.LegacyFlat2] = new(
            0.588,
            new(-0.977, 0.045, -0.209, -0.274, 0.002),
            new(-0.7, -0.7, 0.14, 0.56, 0.171),
            new(0.977, -0.023, 0.213, 0.283, -0.002)),
        [LightRig.LegacyFlat3] = new(
            0.607,
            new(-0.989, -0.008, -0.147, -0.284, 0),
            new(-0.98, -0.002, 0.197, 0.557, 0.159),
            new(0.987, 0.002, 0.159, 0.264, 0)),
        [LightRig.LegacyFlat4] = new(
            0.607,
            new(-0.706, 0.695, 0.138, 0.55, 0.174),
            new(0.984, 0.032, 0.176, 0.265, -0.002),
            new(-0.986, -0.067, -0.154, -0.292, 0.002)),
        [LightRig.LegacyNormal1] = new(
            0.333,
            new RigLight(0, 0, 1, 0.85, 0.197)),
        [LightRig.LegacyNormal2] = new(
            0.322,
            new(-0.147, -0.223, 0.964, -0.493, -0.002),
            new(-0.702, -0.699, 0.138, 0.672, 0.198),
            new(0.196, -0.207, 0.958, 0.541, -0.001)),
        [LightRig.LegacyNormal3] = new(
            0.382,
            new(-0.974, 0, 0.227, 0.458, 0.187),
            new(0.997, -0.008, -0.071, 0.131, 0.005)),
        [LightRig.LegacyNormal4] = new(
            0.473,
            new(-0.713, 0.686, 0.145, 0.486, 0.208),
            new(-0.764, -0.531, 0.367, -0.218, 0.004)),
        [LightRig.LegacyHarsh1] = new(
            0.057,
            new RigLight(0, 0, 1, 1, 0.235)),
        [LightRig.LegacyHarsh2] = new(
            0.051,
            new(0.982, 0.019, 0.19, 0.212, 0.002),
            new(-0.699, -0.701, 0.141, 0.797, 0.236)),
        [LightRig.LegacyHarsh3] = new(
            0.081,
            new(0.992, 0.018, 0.126, 0.179, 0.002),
            new(-0.982, 0.002, 0.189, 0.747, 0.217)),
        [LightRig.LegacyHarsh4] = new(
            0.051,
            new(-0.696, 0.704, 0.139, 0.794, 0.239),
            new(0.978, -0.002, 0.207, 0.214, 0)),
    }.ToFrozenDictionary();

    /// <summary>The lights of a rig.</summary>
    /// <param name="rig">The rig.</param>
    internal static LightRigLights Of(LightRig rig) => Rigs[rig];
}
