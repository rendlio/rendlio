using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §11.6's per-font handoff as one JSON document — every member but the bytes, in the order
/// <c>IPdfEmitter.EmbedFont</c> takes them, with the bytes' SHA-256 so that the two committed files
/// describe each other.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written by hand rather than serialized.</b> LF-terminated, ASCII, keys and gids in the
/// handoff's own ascending order, so the file is the same on every host and reviewable as a diff.
/// A serializer would put the ordering, the escaping and the line endings in a library's hands, and
/// FS-00 §3 R4 wants them in this file's.
/// </para>
/// <para>
/// <b>One writer, because every emitter fixture with a font reads one shape.</b>
/// <c>tests/Rendlio.Render.Pdf.Tests/MinTextFixture.cs</c> and its <c>a2b-notdef-tofu</c> sibling
/// parse these files back into a <c>PdfFontPayload</c>; a second producer that spelled a key
/// differently would be a fixture the reader silently mis-loads. <see cref="MinTextRecipe"/> and
/// <see cref="NotdefTofuRecipe"/> both come here.
/// </para>
/// </remarks>
internal static class HandoffJson
{
    /// <summary>Writes one handoff.</summary>
    /// <param name="subset">The handoff FS-06 §11.6 produced.</param>
    /// <param name="subsetFile">The name of the file the bytes are committed as, beside the JSON.</param>
    /// <returns>The JSON text.</returns>
    internal static string Write(FontSubset subset, string subsetFile)
    {
        var json = new StringBuilder();
        json.Append("{\n");
        json.Append("  \"irFontId\": ").Append(subset.IrFontId.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        json.Append("  \"subsetFile\": \"").Append(subsetFile).Append("\",\n");
        json.Append("  \"subsetSha256\": \"").Append(Convert.ToHexString(SHA256.HashData(subset.SubsetBytes.Span)).ToLowerInvariant()).Append("\",\n");
        json.Append("  \"subsetTag\": \"").Append(subset.SubsetTag).Append("\",\n");
        json.Append("  \"unitsPerEm\": ").Append(subset.UnitsPerEm.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        json.Append("  \"glyphCount\": ").Append(subset.GlyphCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        FontDescriptorFacts facts = subset.Descriptor;
        json.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"  \"descriptor\": {{ \"isCff\": {(facts.IsCff ? "true" : "false")}, \"xMin\": {facts.XMin}, \"yMin\": {facts.YMin}, \"xMax\": {facts.XMax}, \"yMax\": {facts.YMax}, \"italicAngle\": {facts.ItalicAngle}, "));
        json.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"\"ascent\": {facts.Ascent}, \"descent\": {facts.Descent}, \"capHeight\": {facts.CapHeight?.ToString(CultureInfo.InvariantCulture) ?? "null"}, \"stemV\": {facts.StemV} }},\n"));
        json.Append("  \"usedGids\": [")
            .Append(string.Join(", ", subset.UsedGids.Select(static gid => gid.ToString(CultureInfo.InvariantCulture))))
            .Append("],\n");

        json.Append("  \"gidToAdvance\": {\n");
        json.Append(string.Join(
            ",\n",
            subset.GidToAdvance.Select(static entry =>
                "    \"" + entry.Key.ToString(CultureInfo.InvariantCulture) + "\": " + entry.Value.ToString(CultureInfo.InvariantCulture))));
        json.Append("\n  },\n");

        json.Append("  \"gidToUnicode\": {\n");
        json.Append(string.Join(
            ",\n",
            subset.GidToUnicode.Select(static entry =>
                "    \"" + entry.Key.ToString(CultureInfo.InvariantCulture) + "\": " + JsonString(entry.Value))));
        json.Append("\n  }\n");
        json.Append("}\n");
        return json.ToString();
    }

    /// <summary>A string as a JSON literal, ASCII only: the two characters JSON must escape, control characters, and everything above U+007E as <c>\uXXXX</c>.</summary>
    /// <param name="value">The string.</param>
    /// <returns>The literal, quotes included.</returns>
    private static string JsonString(string value)
    {
        var literal = new StringBuilder("\"");
        foreach (char unit in value)
        {
            switch (unit)
            {
                case '"':
                    literal.Append("\\\"");
                    break;
                case '\\':
                    literal.Append("\\\\");
                    break;
                default:
                    if (unit is < ' ' or > '~')
                    {
                        literal.Append("\\u").Append(((int)unit).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        literal.Append(unit);
                    }

                    break;
            }
        }

        return literal.Append('"').ToString();
    }
}
