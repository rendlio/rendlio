namespace Rendlio.Layout;

/// <summary>What an <c>a:path/@path="shape"</c> gradient runs along (FS-19 §4).</summary>
internal enum GradientWay
{
    /// <summary>The whole outline.</summary>
    Outline,

    /// <summary>The first run of the outline alone: a can's body without its lid.</summary>
    FirstRun,

    /// <summary>The bounds of the outline.</summary>
    Bounds,

    /// <summary>Nothing of the shape: circles about the middle of the tile.</summary>
    Circles,
}
