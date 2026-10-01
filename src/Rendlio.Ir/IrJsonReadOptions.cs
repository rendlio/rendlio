namespace Rendlio.Ir;

/// <summary>Options for reading IR JSON.</summary>
public sealed class IrJsonReadOptions
{
    /// <summary>The default options: base64 image bytes only, no external resolution.</summary>
    public static IrJsonReadOptions Default { get; } = new();

    /// <summary>
    /// Resolves the harness image externalization form (FS-08 §6): given the reference text after
    /// <see cref="IrJson.ExternalImagePrefix"/> — for example <c>"images/0.png"</c> — it returns the
    /// image bytes. <see langword="null"/> (the default) makes an externalized reference a read
    /// error, which keeps <c>Rendlio.Ir</c> free of I/O (FS-00 §3 R3).
    /// </summary>
    public Func<string, byte[]>? ExternalImageResolver { get; init; }
}
