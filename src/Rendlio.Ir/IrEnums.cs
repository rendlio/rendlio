namespace Rendlio.Ir;

/// <summary>Fill rule for <see cref="IrFillPathOp"/> (FS-08 §3.1).</summary>
public enum IrFillRule
{
    /// <summary>Non-zero winding rule. JSON token <c>"nonzero"</c>.</summary>
    Nonzero,

    /// <summary>Even-odd rule. JSON token <c>"evenodd"</c>.</summary>
    Evenodd,
}

/// <summary>Stroke end-cap style for <see cref="IrStrokePathOp"/> (FS-08 §3.1). Default <see cref="Butt"/>.</summary>
public enum IrLineCap
{
    /// <summary>Squared off at the endpoint. JSON token <c>"butt"</c>.</summary>
    Butt,

    /// <summary>Semicircular cap. JSON token <c>"round"</c>.</summary>
    Round,

    /// <summary>Square cap projecting half the stroke width. JSON token <c>"square"</c>.</summary>
    Square,
}

/// <summary>Stroke join style for <see cref="IrStrokePathOp"/> (FS-08 §3.1). Default <see cref="Miter"/>.</summary>
public enum IrLineJoin
{
    /// <summary>Mitered join. JSON token <c>"miter"</c>.</summary>
    Miter,

    /// <summary>Rounded join. JSON token <c>"round"</c>.</summary>
    Round,

    /// <summary>Bevelled join. JSON token <c>"bevel"</c>.</summary>
    Bevel,
}

/// <summary>
/// Base direction of a shaped run. Glyphs are always stored in visual order — emitters never
/// reorder — while <see cref="IrTextOp.Unicode"/> stays in logical order (FS-08 §3.1).
/// </summary>
public enum IrTextDirection
{
    /// <summary>Left-to-right. JSON token <c>"ltr"</c>.</summary>
    Ltr,

    /// <summary>Right-to-left. JSON token <c>"rtl"</c>.</summary>
    Rtl,
}
