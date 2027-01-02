using System.Xml;
using Rendlio.Model;

namespace Rendlio.Ooxml;

/// <summary>
/// A frame's effect blocks while they are read: what they state, and whether the frame has an
/// <c>a:effectLst</c> of its own.
/// </summary>
/// <param name="Value">The effects.</param>
/// <param name="Listed">
/// Whether an <c>a:effectLst</c> or an <c>a:effectDag</c> is there, an empty one too: Excel then takes none of
/// the style's (FS-19 §6).
/// </param>
/// <param name="Staged">
/// Whether an <c>a:sp3d</c> states something where a scene may stand that the frame does not name: the style of a diagram has
/// one for all its shapes together.
/// </param>
internal readonly record struct StatedEffects(ShapeEffects Value, bool Listed, bool Staged = false)
{
    /// <summary>
    /// The frame's effects: each of its own blocks where it states one, an empty one too, else the one its style brings
    /// (measured). An <c>a:sp3d</c> without an <c>a:scene3d</c> shows nothing, and is undrawn in a diagram. One of a material
    /// that is farther from Excel's page under any light here than without one has none.
    /// </summary>
    /// <param name="styled">What the style's <c>a:effectRef</c> resolves to.</param>
    /// <returns>The effects.</returns>
    internal ShapeEffects Over(ShapeEffects styled)
    {
        ShapeEffects scene = Value.Light is null ? styled : Value;
        ShapeEffects body = Value.Depth is null ? styled : Value;
        bool lit = scene.Light is not null;
        bool drawn = lit && body.Depth?.Material != ShapeMaterial.Flat;
        return (Listed ? Value : styled) with
        {
            HasScene3D = lit && scene.HasScene3D,
            HasShape3D = lit ? body.HasShape3D : Staged,
            Light = drawn ? scene.Light : null,
            Depth = drawn ? body.Depth : null,
        };
    }
}

/// <content>FS-19 §6's effects and the picture of an <c>a:blipFill</c> (§4.2).</content>
internal sealed partial class DrawingMlReader
{
    private const string OuterShadowElement = "outerShdw";
    private const string InnerShadowElement = "innerShdw";
    private const string PresetShadowElement = "prstShdw";
    private const string GlowElement = "glow";
    private const string SoftEdgeElement = "softEdge";
    private const string ReflectionElement = "reflection";

    /// <summary>100 % in thousandths of a percent.</summary>
    private const int WholePercentage = 100_000;

    /// <summary>6 pt: the width and the height of a bevel that states none.</summary>
    private const long DefaultBevel = 76_200;

    /// <summary>45°, which each of the eight directions of a light stands from the next.</summary>
    private const int EighthOfATurn = 2_700_000;

    /// <summary>90°: the way a reflection fades where it names none.</summary>
    private const int Downwards = 5_400_000;

    /// <summary>Folds the element the reader is on into a frame's effects (FS-19 §6).</summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <param name="effects">The effects so far.</param>
    /// <returns>
    /// The effects with this element's contribution, and whether this method <em>consumed</em> the element. A
    /// caller inside <see cref="XmlSubtree.Children"/> must return that flag, because a claiming visitor
    /// owns its child and a non-claiming one has its child skipped for it.
    /// </returns>
    /// <remarks>
    /// <b>An empty block states no effect</b>, and "empty" is "has no element child", not "is a self-closing
    /// tag": a pretty-printed <c>&lt;a:effectLst&gt;\n&lt;/a:effectLst&gt;</c> is empty as well.
    /// </remarks>
    internal (StatedEffects Effects, bool Consumed) Effects(XmlReader reader, StatedEffects effects)
    {
        if (!IsDrawingMl(reader))
        {
            return (effects, false);
        }

        ShapeEffects value = effects.Value;
        switch (reader.LocalName)
        {
            case EffectListElement:
                XmlSubtree.Children(reader, () =>
                {
                    ShapeEffects? read = Effect(reader, value);
                    value = read ?? value with { HasOtherEffect = true };
                    return read is not null;
                });
                return (effects with { Value = value, Listed = true }, true);

            case EffectDagElement:
                return (effects with { Value = value with { HasOtherEffect = true }, Listed = true }, false);

            case Scene3DElement:
                (ShapeLight light, bool aside) = Scene(reader);
                return (effects with { Value = value with { Light = light, HasScene3D = aside } }, true);

            case Shape3DElement:
                bool staged = InDiagram && (reader.HasAttributes || !reader.IsEmptyElement);
                (ShapeDepth depth, bool undrawn) = Depth(reader);
                return (effects with { Value = value with { Depth = depth, HasShape3D = undrawn }, Staged = staged }, true);

            default:
                return (effects, false);
        }
    }

    /// <summary>
    /// One child of an <c>a:effectLst</c>, read to its end; or null, with the reader where it was, for one that
    /// §6 has no rule for.
    /// </summary>
    private ShapeEffects? Effect(XmlReader reader, ShapeEffects effects)
    {
        if (!IsDrawingMl(reader))
        {
            return null;
        }

        switch (reader.LocalName)
        {
            case OuterShadowElement when effects.Shadow is null:
                return Read(Shadow(reader), shadow => effects with { Shadow = shadow });

            // shdw1 is a shadow moved by a distance, with nothing else to state (measured).
            case PresetShadowElement when effects.Shadow is null && reader.GetAttribute("prst") == "shdw1":
                return Read(Shadow(reader), shadow => effects with { Shadow = shadow });

            case InnerShadowElement when effects.InnerShadow is null:
                return Read(Shadow(reader), shadow => effects with { InnerShadow = shadow });

            case GlowElement when effects.Glow is null:
                long radius = PositiveEmu(reader, "rad", "glow/@rad") ?? 0;
                return Read(ReadColorContainer(reader), color => effects with { Glow = new ShapeGlow(color, radius) });

            case SoftEdgeElement when effects.SoftEdge is null:
                long soft = PositiveEmu(reader, "rad", "softEdge/@rad") ?? 0;
                XmlSubtree.Skip(reader);
                return effects with { SoftEdge = soft };

            case ReflectionElement when effects.Reflection is null && Reflection(reader) is { } reflection:
                XmlSubtree.Skip(reader);
                return effects with { Reflection = reflection };

            default:
                return null;
        }

        // One that names no colour is read to its end and is an effect all the same.
        ShapeEffects Read<T>(T? found, Func<T, ShapeEffects> with)
            where T : class => found is null ? effects with { HasOtherEffect = true } : with(found);
    }

    /// <summary>The attributes of an <c>a:reflection</c>, or null for one that §6 has no rule for.</summary>
    private ShapeReflection? Reflection(XmlReader reader)
    {
        string Path(string attribute) => string.Concat(ReflectionElement, "/@", attribute);
        int Share(string attribute, int absent) =>
            Math.Clamp(Percent(reader, attribute, Path(attribute)) ?? absent, 0, WholePercentage);

        int scale = Percent(reader, "sy", Path("sy")) ?? WholePercentage;
        if (scale > 0
            || (Percent(reader, "sx", Path("sx")) ?? WholePercentage) != WholePercentage
            || (Angle(reader, "kx", Path("kx")) ?? 0) != 0
            || (Angle(reader, "ky", Path("ky")) ?? 0) != 0
            || (Angle(reader, "fadeDir", Path("fadeDir")) ?? Downwards) != Downwards)
        {
            return null;
        }

        return new ShapeReflection(
            PositiveEmu(reader, "blurRad", Path("blurRad")) ?? 0,
            Share("stA", WholePercentage),
            Share("stPos", 0),
            Share("endA", 0),
            Share("endPos", WholePercentage),
            PositiveEmu(reader, "dist", Path("dist")) ?? 0,
            Angle(reader, "dir", Path("dir")) ?? 0,
            scale,
            Alignment(reader, Path("algn"), RectangleAlignment.Bottom),
            XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("rotWithShape"), Path("rotWithShape"), _report, _where) ?? true);
    }

    private ShapeShadow? Shadow(XmlReader reader)
    {
        string element = reader.LocalName;
        string Path(string attribute) => string.Concat(element, "/@", attribute);

        var shadow = new ShapeShadow(
            Color: null,
            PositiveEmu(reader, "blurRad", Path("blurRad")) ?? 0,
            PositiveEmu(reader, "dist", Path("dist")) ?? 0,
            Angle(reader, "dir", Path("dir")) ?? 0,
            Percent(reader, "sx", Path("sx")) ?? WholePercentage,
            Percent(reader, "sy", Path("sy")) ?? WholePercentage,
            Angle(reader, "kx", Path("kx")) ?? 0,
            Angle(reader, "ky", Path("ky")) ?? 0,
            Alignment(reader, Path("algn"), RectangleAlignment.Bottom),
            XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("rotWithShape"), Path("rotWithShape"), _report, _where) ?? true);

        return ReadColorContainer(reader) is { } color ? shadow with { Color = color } : null;
    }

    private RectangleAlignment Alignment(XmlReader reader, string path, RectangleAlignment absent) => reader.GetAttribute("algn") switch
    {
        null => absent,
        "tl" => RectangleAlignment.TopLeft,
        "t" => RectangleAlignment.Top,
        "tr" => RectangleAlignment.TopRight,
        "l" => RectangleAlignment.Left,
        "ctr" => RectangleAlignment.Center,
        "r" => RectangleAlignment.Right,
        "bl" => RectangleAlignment.BottomLeft,
        "b" => RectangleAlignment.Bottom,
        "br" => RectangleAlignment.BottomRight,
        { } other => OutOfSet(other, path, absent),
    };

    /// <summary>
    /// The light of an <c>a:scene3d</c>, read to its end, and whether it has another camera than the one that looks
    /// straight on, or turns it.
    /// </summary>
    private (ShapeLight Light, bool Aside) Scene(XmlReader reader)
    {
        var light = new ShapeLight(LightRig.ThreePoint);
        bool aside = false;
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case "camera":
                    aside |= reader.GetAttribute("prst") != "orthographicFront";
                    XmlSubtree.Children(reader, () =>
                    {
                        aside |= IsDrawingMl(reader)
                            && reader.LocalName == "rot"
                            && (States(reader, "lat") || States(reader, "lon") || States(reader, "rev"));
                        return false;
                    });
                    return true;

                case "lightRig":
                    light = new ShapeLight(Rig(reader), LitFrom(reader));
                    XmlSubtree.Children(reader, () =>
                    {
                        if (IsDrawingMl(reader) && reader.LocalName == "rot")
                        {
                            // It takes the place of @dir, also where it turns nothing (measured).
                            light = light with
                            {
                                Direction = 0,
                                Latitude = Angle(reader, "lat", "lightRig/rot/@lat") ?? 0,
                                Longitude = Angle(reader, "lon", "lightRig/rot/@lon") ?? 0,
                                Revolution = Angle(reader, "rev", "lightRig/rot/@rev") ?? 0,
                            };
                        }

                        return false;
                    });
                    return true;

                default:
                    return false;
            }
        });

        return (light, aside);
    }

    private LightRig Rig(XmlReader reader) => reader.GetAttribute("rig") switch
    {
        null => LightRig.ThreePoint,
        "threePt" => LightRig.ThreePoint,
        "balanced" => LightRig.Balanced,
        "soft" => LightRig.Soft,
        "harsh" => LightRig.Harsh,
        "flood" => LightRig.Flood,
        "contrasting" => LightRig.Contrasting,
        "morning" => LightRig.Morning,
        "sunrise" => LightRig.Sunrise,
        "sunset" => LightRig.Sunset,
        "chilly" => LightRig.Chilly,
        "freezing" => LightRig.Freezing,
        "flat" => LightRig.Flat,
        "twoPt" => LightRig.TwoPoint,
        "glow" => LightRig.Glow,
        "brightRoom" => LightRig.BrightRoom,
        "legacyFlat1" => LightRig.LegacyFlat1,
        "legacyFlat2" => LightRig.LegacyFlat2,
        "legacyFlat3" => LightRig.LegacyFlat3,
        "legacyFlat4" => LightRig.LegacyFlat4,
        "legacyNormal1" => LightRig.LegacyNormal1,
        "legacyNormal2" => LightRig.LegacyNormal2,
        "legacyNormal3" => LightRig.LegacyNormal3,
        "legacyNormal4" => LightRig.LegacyNormal4,
        "legacyHarsh1" => LightRig.LegacyHarsh1,
        "legacyHarsh2" => LightRig.LegacyHarsh2,
        "legacyHarsh3" => LightRig.LegacyHarsh3,
        "legacyHarsh4" => LightRig.LegacyHarsh4,
        { } other => OutOfSet(other, "lightRig/@rig", LightRig.ThreePoint),
    };

    /// <summary><c>a:lightRig/@dir</c> as the angle that turns its lights, clockwise from the top.</summary>
    private int LitFrom(XmlReader reader) => EighthOfATurn * (reader.GetAttribute("dir") switch
    {
        null or "t" => 0,
        "tr" => 1,
        "r" => 2,
        "br" => 3,
        "b" => 4,
        "bl" => 5,
        "l" => 6,
        "tl" => 7,
        { } other => OutOfSet(other, "lightRig/@dir", 0),
    });

    /// <summary>
    /// What an <c>a:sp3d</c>, read to its end, states of the body, and whether it states a contour or a material
    /// without a rule. Its height and its <c>a:bevelB</c> say that there is a body and, as its <c>@z</c>, do not show from the front.
    /// </summary>
    private (ShapeDepth Depth, bool Undrawn) Depth(XmlReader reader)
    {
        bool contoured = PositiveEmu(reader, "contourW", "sp3d/@contourW") is > 0;
        ShapeMaterial? material = reader.GetAttribute("prstMaterial") switch
        {
            null or "warmMatte" => ShapeMaterial.WarmMatte,
            "matte" or "legacyMatte" => ShapeMaterial.Matte,
            "plastic" => ShapeMaterial.Plastic,
            "softEdge" => ShapeMaterial.SoftEdge,
            "flat" => ShapeMaterial.Flat,
            _ => null,
        };
        bool solid = PositiveEmu(reader, "extrusionH", "sp3d/@extrusionH") is > 0;
        ShapeBevel? bevel = null;
        XmlSubtree.Children(reader, () =>
        {
            if (IsDrawingMl(reader) && reader.LocalName is "bevelT" or "bevelB")
            {
                string face = reader.LocalName;
                long width = PositiveEmu(reader, "w", face + "/@w") ?? DefaultBevel;
                long height = PositiveEmu(reader, "h", face + "/@h") ?? DefaultBevel;
                BevelPreset form = Form(reader, face);
                bool slants = width > 0 && height > 0;
                solid |= slants;
                bevel = face == "bevelB" ? bevel : slants ? new ShapeBevel(width, height, form) : null;
            }

            return false;
        });

        return (new ShapeDepth(material ?? ShapeMaterial.WarmMatte, bevel, solid), contoured || material is null or ShapeMaterial.Flat);
    }

    private BevelPreset Form(XmlReader reader, string face) => reader.GetAttribute("prst") switch
    {
        null or "circle" => BevelPreset.Circle,
        "relaxedInset" => BevelPreset.RelaxedInset,
        "slope" => BevelPreset.Slope,
        "cross" => BevelPreset.Cross,
        "angle" => BevelPreset.Angle,
        "softRound" => BevelPreset.SoftRound,
        "convex" => BevelPreset.Convex,
        "coolSlant" => BevelPreset.CoolSlant,
        "divot" => BevelPreset.Divot,
        "riblet" => BevelPreset.Riblet,
        "hardEdge" => BevelPreset.HardEdge,
        "artDeco" => BevelPreset.ArtDeco,
        { } other => OutOfSet(other, face + "/@prst", BevelPreset.Circle),
    };

    private static bool States(XmlReader reader, string attribute) => reader.GetAttribute(attribute) is not (null or "0");

    /// <summary>The effects FS-19 §6 resolves an <c>a:effectRef</c> to, with <c>phClr</c> substituted.</summary>
    /// <param name="reference">The reference, or null.</param>
    /// <param name="scheme">The theme's style matrix, or null.</param>
    /// <returns>The entry's effects, or <see cref="ShapeEffects.None"/> when the reference addresses none.</returns>
    internal static ShapeEffects ResolveEffects(StyleReference? reference, FormatScheme? scheme)
    {
        if (reference is null || scheme is null)
        {
            return ShapeEffects.None;
        }

        int at = reference.Index - 1;
        return at >= 0 && at < scheme.EffectStyles.Count
            ? Substitute(scheme.EffectStyles[at], reference.Color)
            : ShapeEffects.None;
    }

    private static ShapeEffects Substitute(ShapeEffects effects, ShapeColor? supplied) => effects with
    {
        Shadow = Substitute(effects.Shadow, supplied),
        InnerShadow = Substitute(effects.InnerShadow, supplied),
        Glow = effects.Glow is { } glow ? glow with { Color = glow.Color?.Substituted(supplied) } : null,
    };

    private static ShapeShadow? Substitute(ShapeShadow? shadow, ShapeColor? supplied) =>
        shadow is null ? null : shadow with { Color = shadow.Color?.Substituted(supplied) };

    /// <summary>The part an <c>asvg:svgBlip</c> in a blip's extension list names, or null.</summary>
    private string? ReadSvgBlip(XmlReader reader)
    {
        string? part = null;
        XmlSubtree.Children(reader, () =>
        {
            XmlSubtree.Children(reader, () =>
            {
                if (reader.LocalName == "svgBlip"
                    && reader.GetAttribute("embed", OoxmlNamespaces.OfficeDocumentRelationships) is { } embed)
                {
                    part ??= _resolve(embed);
                }

                return false;
            });
            return true;
        });

        return part;
    }

    /// <summary>Reads one <c>a:blipFill</c>, leaving the reader on its end tag (FS-19 §4.2).</summary>
    private ShapeFill.Blip ReadBlipFill(XmlReader reader)
    {
        bool rotates = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("rotWithShape"), "blipFill/@rotWithShape", _report, _where) ?? true;
        string? image = null;
        string? svg = null;
        PictureRecolour recolour = new();
        bool other = false;
        PictureCrop? crop = null;
        PictureCrop? fillRect = null;
        BlipTile? tile = null;
        BlipFillMode mode = BlipFillMode.Unspecified;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case BlipElement:
                    // a:blip/@r:embed. A linked picture states @r:link instead and has no bytes in
                    // the package, so it resolves to nothing here rather than being invented — the
                    // reading DrawingReader already takes for an anchored picture.
                    image ??= reader.GetAttribute("embed", OoxmlNamespaces.OfficeDocumentRelationships)
                        is { } embed
                        ? _resolve(embed)
                        : null;
                    XmlSubtree.Children(reader, () =>
                    {
                        if (reader.LocalName == "extLst")
                        {
                            svg ??= ReadSvgBlip(reader);
                            return true;
                        }

                        PictureRecolour? read = IsDrawingMl(reader) ? ReadRecolour(reader, recolour) : null;
                        recolour = read ?? recolour;
                        other |= read is null;
                        return false;
                    });
                    return true;

                case "srcRect":
                    crop ??= ReadSourceRectangle(reader);
                    return false;

                case StretchElement when mode == BlipFillMode.Unspecified:
                    mode = BlipFillMode.Stretch;
                    XmlSubtree.Children(reader, () =>
                    {
                        if (IsDrawingMl(reader) && reader.LocalName == "fillRect")
                        {
                            fillRect ??= ReadFillRectangle(reader);
                        }

                        return false;
                    });
                    return true;

                case TileElement when mode == BlipFillMode.Unspecified:
                    mode = BlipFillMode.Tile;
                    tile = ReadTile(reader);
                    return false;

                default:
                    return false;
            }
        });

        PictureRecolour acts = Acting(recolour);
        return new ShapeFill.Blip(image, mode)
        {
            SvgPartName = svg,
            Crop = crop,
            FillRect = fillRect,
            Tile = tile,
            RotatesWithShape = rotates,
            Recolour = acts == new PictureRecolour() ? null : acts,
            HasOtherEffect = other,
        };
    }

    /// <summary>
    /// An <c>a:fillRect</c>, leaving the reader where it is: how far the picture stands in from each side of its
    /// box, or null where that is nowhere.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The four insets, in thousandths of a percent of the box.</returns>
    internal PictureCrop? ReadFillRectangle(XmlReader reader)
    {
        var insets = new PictureCrop(
            Percent(reader, "l", "fillRect/@l") ?? 0,
            Percent(reader, "t", "fillRect/@t") ?? 0,
            Percent(reader, "r", "fillRect/@r") ?? 0,
            Percent(reader, "b", "fillRect/@b") ?? 0);
        return insets == default ? null : insets;
    }

    /// <summary>An <c>a:tile</c>, leaving the reader where it is.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The tile.</returns>
    internal BlipTile ReadTile(XmlReader reader) => new(
        Emu(reader, "tx", "tile/@tx") ?? 0,
        Emu(reader, "ty", "tile/@ty") ?? 0,
        Percent(reader, "sx", "tile/@sx") ?? WholePercentage,
        Percent(reader, "sy", "tile/@sy") ?? WholePercentage,
        Alignment(reader, "tile/@algn", RectangleAlignment.TopLeft));

    /// <summary>
    /// One effect of a blip that FS-03 §14.1 states as arithmetic, leaving the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the child of the <c>a:blip</c>.</param>
    /// <param name="recolour">The effects so far.</param>
    /// <returns>
    /// The effects with this one, or null for one without a rule, one whose value is outside its rule, and a
    /// second one of the same name.
    /// </returns>
    internal PictureRecolour? ReadRecolour(XmlReader reader, PictureRecolour recolour) => reader.LocalName switch
    {
        "grayscl" when !recolour.Greyscale => recolour with { Greyscale = true },
        "biLevel" when recolour.Threshold is null && ReadShare(reader, "thresh", "biLevel/@thresh") is { } threshold =>
            recolour with { Threshold = threshold },
        "lum" when recolour.Luminance is null && Luminance(reader) is { } luminance =>
            recolour with { Luminance = luminance },
        "alphaModFix" when recolour.Alpha is null => reader.GetAttribute("amt") is null
            ? recolour with { Alpha = WholePercentage }
            : ReadShare(reader, "amt", "alphaModFix/@amt") is { } amount ? recolour with { Alpha = amount } : null,
        _ => null,
    };

    /// <summary>
    /// A blip's effects without those that change no sample: the whole alpha and a luminance of nothing. An edit
    /// that changes nothing would cost a photograph its own form.
    /// </summary>
    /// <param name="recolour">The effects as they were read.</param>
    /// <returns>The ones that act.</returns>
    internal static PictureRecolour Acting(PictureRecolour recolour) => recolour with
    {
        Alpha = recolour.Alpha is WholePercentage ? null : recolour.Alpha,
        Luminance = recolour.Luminance == new PictureLuminance(0, 0) ? null : recolour.Luminance,
    };

    /// <summary>A percentage from nothing to the whole, or null for any other value.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="path">Its path, for W2010.</param>
    /// <returns>The percentage, in thousandths.</returns>
    internal int? ReadShare(XmlReader reader, string attribute, string path) =>
        Percent(reader, attribute, path) is { } value and >= 0 and <= WholePercentage ? value : null;

    private PictureLuminance? Luminance(XmlReader reader)
    {
        int bright = Percent(reader, "bright", "lum/@bright") ?? 0;
        int contrast = Percent(reader, "contrast", "lum/@contrast") ?? 0;

        // At a contrast of 100 % the rule's slope has no value.
        return bright is >= -WholePercentage and <= WholePercentage && contrast is >= -WholePercentage and < WholePercentage
            ? new PictureLuminance(bright, contrast)
            : null;
    }
}
