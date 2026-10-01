namespace Rendlio.Ir;

/// <summary>
/// The JSON tokens of the constrained IR value sets (FS-08 §3.1) and their inverse mapping.
/// Unknown tokens are a hard read failure: the IR is frozen at 1.0, so an unrecognized token
/// means the producer and the consumer disagree.
/// </summary>
internal static class IrTokens
{
    internal const string Nonzero = "nonzero";
    internal const string Evenodd = "evenodd";
    internal const string Butt = "butt";
    internal const string Round = "round";
    internal const string Square = "square";
    internal const string Miter = "miter";
    internal const string Bevel = "bevel";
    internal const string Ltr = "ltr";
    internal const string Rtl = "rtl";

    internal static string ToToken(IrFillRule value) => value switch
    {
        IrFillRule.Nonzero => Nonzero,
        IrFillRule.Evenodd => Evenodd,
        _ => throw Undefined(nameof(IrFillRule), (int)value),
    };

    internal static string ToToken(IrLineCap value) => value switch
    {
        IrLineCap.Butt => Butt,
        IrLineCap.Round => Round,
        IrLineCap.Square => Square,
        _ => throw Undefined(nameof(IrLineCap), (int)value),
    };

    internal static string ToToken(IrLineJoin value) => value switch
    {
        IrLineJoin.Miter => Miter,
        IrLineJoin.Round => Round,
        IrLineJoin.Bevel => Bevel,
        _ => throw Undefined(nameof(IrLineJoin), (int)value),
    };

    internal static string ToToken(IrTextDirection value) => value switch
    {
        IrTextDirection.Ltr => Ltr,
        IrTextDirection.Rtl => Rtl,
        _ => throw Undefined(nameof(IrTextDirection), (int)value),
    };

    internal static IrFillRule ParseFillRule(string token, string path) => token switch
    {
        Nonzero => IrFillRule.Nonzero,
        Evenodd => IrFillRule.Evenodd,
        _ => throw UnknownToken(token, path, "nonzero, evenodd"),
    };

    internal static IrLineCap ParseLineCap(string token, string path) => token switch
    {
        Butt => IrLineCap.Butt,
        Round => IrLineCap.Round,
        Square => IrLineCap.Square,
        _ => throw UnknownToken(token, path, "butt, round, square"),
    };

    internal static IrLineJoin ParseLineJoin(string token, string path) => token switch
    {
        Miter => IrLineJoin.Miter,
        Round => IrLineJoin.Round,
        Bevel => IrLineJoin.Bevel,
        _ => throw UnknownToken(token, path, "miter, round, bevel"),
    };

    internal static IrTextDirection ParseTextDirection(string token, string path) => token switch
    {
        Ltr => IrTextDirection.Ltr,
        Rtl => IrTextDirection.Rtl,
        _ => throw UnknownToken(token, path, "ltr, rtl"),
    };

    private static IrFormatException Undefined(string enumName, int value) =>
        new(FormattableString.Invariant($"{enumName} value {value} is not defined in IR 1.0 (FS-08 §3.1)."));

    private static IrFormatException UnknownToken(string token, string path, string allowed) =>
        new(FormattableString.Invariant($"{path}: '{token}' is not a value of IR 1.0; expected one of {allowed} (FS-08 §3.1)."));
}
