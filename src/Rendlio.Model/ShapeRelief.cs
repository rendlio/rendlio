namespace Rendlio.Model;

/// <summary>How an <c>a:scene3d</c> lights a frame (FS-19 §6.1).</summary>
/// <param name="Rig"><c>a:lightRig/@rig</c>.</param>
/// <param name="Direction">
/// <c>@dir</c> as the angle its lights are turned by, in 60000ths of a degree, clockwise from the top: 0 beside an <c>a:rot</c>.
/// </param>
/// <param name="Latitude"><c>a:lightRig/a:rot/@lat</c>, in 60000ths of a degree.</param>
/// <param name="Longitude"><c>@lon</c>, the same way.</param>
/// <param name="Revolution"><c>@rev</c>, the same way.</param>
public sealed record ShapeLight(LightRig Rig, int Direction = 0, int Latitude = 0, int Longitude = 0, int Revolution = 0);

/// <summary>What an <c>a:sp3d</c> states of a frame's body (FS-19 §6.1).</summary>
/// <param name="Material"><c>@prstMaterial</c>, or the one it is drawn as.</param>
/// <param name="Bevel"><c>a:bevelT</c>, or null where there is none or where it has no width or no height.</param>
/// <param name="Solid">Whether it makes a body of the frame: it has a height, or a bevel on either of its faces.</param>
public sealed record ShapeDepth(
    ShapeMaterial Material = ShapeMaterial.WarmMatte, ShapeBevel? Bevel = null, bool Solid = false);

/// <summary><c>a:bevelT</c>: the slanted edge of the face that is seen.</summary>
/// <param name="Width"><c>@w</c> in EMU: how far it reaches in from the edge.</param>
/// <param name="Height"><c>@h</c> in EMU.</param>
/// <param name="Preset"><c>@prst</c>: the form of its slope.</param>
public sealed record ShapeBevel(long Width, long Height, BevelPreset Preset);

/// <summary>The materials that a rule draws, and the one whose frames are drawn without any light.</summary>
public enum ShapeMaterial
{
    /// <summary><c>warmMatte</c>, which is also what an absent <c>@prstMaterial</c> means.</summary>
    WarmMatte,

    /// <summary><c>matte</c> and <c>legacyMatte</c>: no light is thrown back as such.</summary>
    Matte,

    /// <summary><c>plastic</c>.</summary>
    Plastic,

    /// <summary><c>softEdge</c>.</summary>
    SoftEdge,

    /// <summary>
    /// <c>flat</c>. Excel leaves the face its own colour and makes the edges dark. A frame without light and bevel is nearer to
    /// that than one in any other material, and so it is drawn like that.
    /// </summary>
    Flat,
}

/// <summary><c>ST_BevelPresetType</c>.</summary>
public enum BevelPreset
{
    /// <summary><c>circle</c>, the default.</summary>
    Circle,

    /// <summary><c>relaxedInset</c>.</summary>
    RelaxedInset,

    /// <summary><c>slope</c>.</summary>
    Slope,

    /// <summary><c>cross</c>.</summary>
    Cross,

    /// <summary><c>angle</c>.</summary>
    Angle,

    /// <summary><c>softRound</c>.</summary>
    SoftRound,

    /// <summary><c>convex</c>.</summary>
    Convex,

    /// <summary><c>coolSlant</c>.</summary>
    CoolSlant,

    /// <summary><c>divot</c>.</summary>
    Divot,

    /// <summary><c>riblet</c>.</summary>
    Riblet,

    /// <summary><c>hardEdge</c>.</summary>
    HardEdge,

    /// <summary><c>artDeco</c>.</summary>
    ArtDeco,
}

/// <summary><c>ST_LightRigType</c>.</summary>
public enum LightRig
{
    /// <summary><c>threePt</c>.</summary>
    ThreePoint,

    /// <summary><c>balanced</c>.</summary>
    Balanced,

    /// <summary><c>soft</c>.</summary>
    Soft,

    /// <summary><c>harsh</c>.</summary>
    Harsh,

    /// <summary><c>flood</c>.</summary>
    Flood,

    /// <summary><c>contrasting</c>.</summary>
    Contrasting,

    /// <summary><c>morning</c>.</summary>
    Morning,

    /// <summary><c>sunrise</c>.</summary>
    Sunrise,

    /// <summary><c>sunset</c>.</summary>
    Sunset,

    /// <summary><c>chilly</c>.</summary>
    Chilly,

    /// <summary><c>freezing</c>.</summary>
    Freezing,

    /// <summary><c>flat</c>.</summary>
    Flat,

    /// <summary><c>twoPt</c>.</summary>
    TwoPoint,

    /// <summary><c>glow</c>.</summary>
    Glow,

    /// <summary><c>brightRoom</c>.</summary>
    BrightRoom,

    /// <summary><c>legacyFlat1</c>.</summary>
    LegacyFlat1,

    /// <summary><c>legacyFlat2</c>.</summary>
    LegacyFlat2,

    /// <summary><c>legacyFlat3</c>.</summary>
    LegacyFlat3,

    /// <summary><c>legacyFlat4</c>.</summary>
    LegacyFlat4,

    /// <summary><c>legacyNormal1</c>.</summary>
    LegacyNormal1,

    /// <summary><c>legacyNormal2</c>.</summary>
    LegacyNormal2,

    /// <summary><c>legacyNormal3</c>.</summary>
    LegacyNormal3,

    /// <summary><c>legacyNormal4</c>.</summary>
    LegacyNormal4,

    /// <summary><c>legacyHarsh1</c>.</summary>
    LegacyHarsh1,

    /// <summary><c>legacyHarsh2</c>.</summary>
    LegacyHarsh2,

    /// <summary><c>legacyHarsh3</c>.</summary>
    LegacyHarsh3,

    /// <summary><c>legacyHarsh4</c>.</summary>
    LegacyHarsh4,
}
