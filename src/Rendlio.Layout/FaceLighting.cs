using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>The lights that fall on a frame, and the colour a face has under them (FS-19 §6.1).</summary>
internal sealed class FaceLighting
{
    private readonly LightStrength _everywhere;
    private readonly RigLight[] _lights;
    private readonly int _sharpness;

    /// <summary>Lights a frame.</summary>
    /// <param name="light">The light of its scene.</param>
    /// <param name="material">What it is made of.</param>
    /// <param name="turned">
    /// What the frame is turned by: its light is turned with it, and with no mirror. That of a rig whose name begins with
    /// <c>legacy</c> stays where it is (measured).
    /// </param>
    internal FaceLighting(ShapeLight light, ShapeMaterial material, long turned)
    {
        // Measured: how much of a light each of them throws back as a mirror does, and how narrow that is.
        (double shine, _sharpness) = material switch
        {
            ShapeMaterial.Matte => (0.0, 8),
            ShapeMaterial.Plastic => (1.94, 11),
            ShapeMaterial.SoftEdge => (2.76, 31),
            _ => (1.0, 8),
        };
        var rig = LightRigLights.Of(light.Rig);
        _everywhere = rig.Everywhere;
        _lights = [.. rig.Lights.Select(Turned)];

        RigLight Turned(RigLight one)
        {
            (double x, double y, double z) = (one.X, one.Y, one.Z);
            (x, y) = Turn(x, y, light.Direction);
            (x, y) = Turn(x, y, light.Revolution);
            (y, z) = Turn(y, z, light.Latitude);
            (z, x) = Turn(z, x, light.Longitude);
            (x, y) = Turn(x, y, light.Rig >= LightRig.LegacyFlat1 ? 0 : turned);
            LightStrength spark = one.Shine;
            return new RigLight(x, y, z, one.Spread, new LightStrength(spark.R * shine, spark.G * shine, spark.B * shine));
        }
    }

    /// <summary>The colour of a face.</summary>
    /// <param name="r">Its own red,</param>
    /// <param name="g">its own green</param>
    /// <param name="b">and its own blue.</param>
    /// <param name="strength">How much of it there is, from nothing to 1: what shines on it is there whole.</param>
    /// <param name="fallsRight">How steeply it falls to the right: the tangent, 0 for a level face.</param>
    /// <param name="fallsDown">How steeply it falls downwards.</param>
    /// <returns>The colour it is seen in.</returns>
    internal (byte R, byte G, byte B) At(byte r, byte g, byte b, double strength, double fallsRight, double fallsDown)
    {
        double up = 1.0 / Math.Sqrt(1.0 + (fallsRight * fallsRight) + (fallsDown * fallsDown));
        double x = fallsRight * up;
        double y = fallsDown * up;
        (double spreadR, double spreadG, double spreadB) = (_everywhere.R, _everywhere.G, _everywhere.B);
        (double shineR, double shineG, double shineB) = (0.0, 0.0, 0.0);
        foreach (RigLight light in _lights)
        {
            double faces = (x * light.X) + (y * light.Y) + (up * light.Z);
            if (faces > 0.0)
            {
                spreadR += light.Spread.R * faces;
                spreadG += light.Spread.G * faces;
                spreadB += light.Spread.B * faces;
            }

            double mirrored = (2.0 * faces * up) - light.Z;
            if (mirrored > 0.0)
            {
                double shines = Power(mirrored, _sharpness) / strength;
                shineR += light.Shine.R * shines;
                shineG += light.Shine.G * shines;
                shineB += light.Shine.B * shines;
            }
        }

        return (Seen(r, spreadR, shineR), Seen(g, spreadG, shineG), Seen(b, spreadB, shineB));
    }

    /// <summary>The colour of a level face.</summary>
    /// <param name="color">Its own colour.</param>
    /// <returns>The colour it is seen in.</returns>
    internal Rgba Level(Rgba color)
    {
        (byte r, byte g, byte b) = At(color.R, color.G, color.B, Math.Max((int)color.A, 1) / 255.0, 0.0, 0.0);
        return new Rgba(((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | color.A);
    }

    private static byte Seen(byte own, double spread, double shine) =>
        (byte)Math.Clamp((own * spread) + (255.0 * shine) + 0.5, 0.0, 255.0);

    private static (double X, double Y) Turn(double x, double y, long angle)
    {
        double cos = DegreeTrig.Cos((double)angle);
        double sin = DegreeTrig.Sin((double)angle);
        return ((x * cos) - (y * sin), (x * sin) + (y * cos));
    }

    /// <summary>A whole power, by products alone: arithmetic every platform agrees on.</summary>
    private static double Power(double value, int exponent)
    {
        double power = 1.0;
        for (int left = exponent; left > 0; left >>= 1)
        {
            if ((left & 1) != 0)
            {
                power *= value;
            }

            value *= value;
        }

        return power;
    }
}
