using Rendlio.Ir;
using Rendlio.Ooxml;

namespace Rendlio.Images;

/// <summary>
/// The four calls FS-01 §2.1's transcode makes that a test has to be able to watch: the governor
/// registration FS-12 §11 item 3 owes before a decode, and the three first-party decoders.
/// </summary>
/// <param name="TrackNativeBytes">
/// FS-12 §7 item 4's registration — <see cref="ResourceGovernor.AddTrackedNativeBytes"/> in a
/// conversion. Called with the bytes a transcode is about to hold before its decoder runs, and with
/// the same amount negated once the PNG exists or the decode was refused.
/// </param>
/// <param name="DecodeBmp"><see cref="BmpDecoder.Decode"/>, given the bytes and the pixel cap.</param>
/// <param name="DecodeGif"><see cref="GifDecoder.Decode"/>, given the bytes and the pixel cap.</param>
/// <param name="DecodeTiff"><see cref="TiffDecoder.Decode"/>, given the bytes and the pixel cap.</param>
/// <remarks>
/// <para>
/// <b>Why seams at all.</b> Two of the transcode's rules are about calls that must <em>not</em>
/// happen — an image FS-12 §11.2 skips never reaches its decoder, and a registration the memory cap
/// refuses ends the run before one does — and a third is about order: the registration precedes the
/// decode and is released after it. None of the three is visible in the report or on the model, so
/// the only way to hold them is to watch the calls. The back-ends answer the same need with the
/// same shape: <c>PngImageTable.TrackNativeBytes</c> is a delegate a conversion fills with the
/// governor's method.
/// </para>
/// <para>
/// <b>Internal, and only one value is ever built outside a test</b> — <see cref="For"/>, which is
/// what <see cref="MediaNormalisation.Apply(GuardedPackage, OpcPartGraph, ResourceGovernor, Rendlio.Report.ReportBuilder, Rendlio.Model.WorkbookModel, Func{string, IReadOnlyList{string}})"/>
/// passes. No consumer of the package can substitute a decoder.
/// </para>
/// </remarks>
internal sealed record TranscodeSeams(
    Action<long> TrackNativeBytes,
    Func<byte[], long, DecodedImage> DecodeBmp,
    Func<byte[], long, GifDecodeResult> DecodeGif,
    Func<byte[], long, TiffDecodeResult> DecodeTiff)
{
    /// <summary>The seams a conversion runs with: the run's governor and the three first-party decoders.</summary>
    /// <param name="governor">The run's governor.</param>
    /// <returns>The seams.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> is null.</exception>
    internal static TranscodeSeams For(ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(governor);

        return new TranscodeSeams(
            governor.AddTrackedNativeBytes,
            static (bytes, maxPixels) => BmpDecoder.Decode(bytes, maxPixels),
            static (bytes, maxPixels) => GifDecoder.Decode(bytes, maxPixels),
            static (bytes, maxPixels) => TiffDecoder.Decode(bytes, maxPixels));
    }
}
