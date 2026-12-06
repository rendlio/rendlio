using System.Collections.Frozen;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>What happened when one declaration was applied to a style.</summary>
internal enum SvgDeclarationOutcome
{
    /// <summary>The property is in FS-01 §2.1.1's subset and the value was recognised.</summary>
    Applied,

    /// <summary>
    /// The name is not a presentation property at all — a structural attribute, or markup a table
    /// names elsewhere. The caller decides; nothing is reported from here.
    /// </summary>
    NotAProperty,

    /// <summary>
    /// A presentation property outside the subset. §2.1.1: "a presentation property outside the
    /// subset — <c>paint-order</c>, <c>vector-effect</c>, <c>mix-blend-mode</c>, <c>clip-path</c>
    /// naming anything but a single axis-aligned rect — is not carried, so a blend mode never
    /// changes the picture in silence."
    /// </summary>
    PropertyNotCarried,

    /// <summary>
    /// A property in the subset carrying a value no table names — the third of §2.1.1's three
    /// shapes. Not carried, and the report entry names the property.
    /// </summary>
    ValueNotCarried,
}

/// <summary>
/// The presentation properties of FS-01 §2.1.1: which names are properties at all, which of those
/// the subset carries, and how a value becomes a field of <see cref="SvgComputedStyle"/>.
/// </summary>
/// <remarks>
/// <para><b>Two questions, deliberately separated.</b> "Is this name a presentation property?" and
/// "does the subset carry it?" have different answers and different consequences. A name that is
/// not a property — <c>id</c>, <c>class</c>, <c>d</c>, <c>xmlns:xlink</c>, <c>data-name</c> — is
/// not a rendering instruction and is skipped without a word, on the same principle §2.1.1's first
/// exception states for elements that "carry neither paint nor geometry". A name that <em>is</em>
/// a property and is outside the subset takes the not-carried path even when it looks harmless,
/// because <c>mix-blend-mode</c> and <c>font-family</c> are indistinguishable to a reader who only
/// knows the subset. FS-01 <b>OPEN-44</b> carries the census that would confirm the first half of
/// that split against real hand-authored parts.</para>
/// <para><b><c>!important</c> is not carried.</b> No table names it, and it is not decoration: it
/// reorders the cascade, so ignoring one would paint a colour the file did not ask for with
/// nothing in the report to say so. It therefore takes the not-carried path like any other
/// unnamed syntax.</para>
/// </remarks>
internal static class SvgProperties
{
    /// <summary>
    /// The longest <c>stroke-dasharray</c> this front will hold. A list past it is refused rather
    /// than truncated — the picture falls back, which is the answer every other unrepresentable
    /// value gets.
    /// </summary>
    internal const int MaximumDashEntries = 1024;

    /// <summary>
    /// Every name SVG 1.1 §C and SVG 2 make a presentation attribute, plus the three §2.1.1 calls
    /// out by name. Membership decides whether an unrecognised name is skipped or falls back; it
    /// says nothing about whether the subset carries it.
    /// </summary>
    private static readonly FrozenSet<string> PresentationProperties = new[]
    {
        "alignment-baseline", "baseline-shift", "clip", "clip-path", "clip-rule", "color",
        "color-interpolation", "color-interpolation-filters", "color-profile", "color-rendering",
        "cursor", "direction", "display", "dominant-baseline", "enable-background", "fill",
        "fill-opacity", "fill-rule", "filter", "flood-color", "flood-opacity", "font",
        "font-family", "font-size", "font-size-adjust", "font-stretch", "font-style",
        "font-variant", "font-weight", "glyph-orientation-horizontal",
        "glyph-orientation-vertical", "image-rendering", "isolation", "kerning", "letter-spacing",
        "lighting-color", "marker", "marker-end", "marker-mid", "marker-start", "mask",
        "mix-blend-mode", "opacity", "overflow", "paint-order", "pointer-events",
        "shape-rendering", "stop-color", "stop-opacity", "stroke", "stroke-dasharray",
        "stroke-dashoffset", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "stroke-opacity", "stroke-width", "text-anchor", "text-decoration", "text-overflow",
        "text-rendering", "transform-origin", "unicode-bidi", "vector-effect", "visibility",
        "white-space", "word-spacing", "writing-mode",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="name"/> is a presentation property, in or out of the subset.</summary>
    /// <param name="name">The attribute or declaration name, already lower-cased by the caller.</param>
    /// <returns>Whether SVG makes it a property.</returns>
    internal static bool IsPresentationProperty(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return PresentationProperties.Contains(name);
    }

    /// <summary>Applies one declaration to a style.</summary>
    /// <param name="current">The element's style so far — the parent's inherited values, plus whatever earlier levels of the cascade set.</param>
    /// <param name="parent">The parent's computed style, which <c>inherit</c> reads.</param>
    /// <param name="name">The property name, already lower-cased and trimmed.</param>
    /// <param name="value">The declaration value, already trimmed.</param>
    /// <param name="result">The style after the declaration; <paramref name="current"/> unchanged unless the outcome is <see cref="SvgDeclarationOutcome.Applied"/>.</param>
    /// <returns>What happened.</returns>
    internal static SvgDeclarationOutcome Apply(
        SvgComputedStyle current,
        SvgComputedStyle parent,
        string name,
        string value,
        out SvgComputedStyle result)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);

        result = current;

        if (!IsPresentationProperty(name))
        {
            return SvgDeclarationOutcome.NotAProperty;
        }

        // CSS matches keyword values ASCII-case-insensitively, and SVG 1.1 section 6 adopts that
        // wholesale -- `MITER` and `miter` are one value, not two. Folded once here rather than at
        // each switch, and with the invariant fold rather than the current culture's: FS-00 section
        // 3 R4, and the Turkish dotted/dotless pair would otherwise take `MITER` somewhere else.
        // NOT applied to the paint, clip-path or dash values below: those carry a colour spelling
        // or a fragment id, and a fragment id is case-SENSITIVE in XML.
        string keyword = value.ToLowerInvariant();

        // `inherit` is the one value every property in the subset accepts, and it always means the
        // PARENT's computed value -- never "whatever `current` already holds". The two coincide
        // only when nothing earlier in the cascade set the property, and when something did,
        // reading `current` lets that earlier level win:
        //
        //     <g fill="#00ff00"><rect fill="#ff0000" style="fill:inherit" .../></g>
        //
        // has to paint GREEN (SVG 1.1 section 6.4, and section 2.1.1's cascade row), and taking
        // `current` paints red -- a wrong colour with no entry, which is the silent deviation
        // FS-09 section 3 forbids. So every name IsCarried lists copies its own field from
        // `parent`, the four non-inherited ones included: for those, `inherit` is the only route by
        // which the parent's value reaches the child at all.
        if (value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            result = name switch
            {
                "fill" => current with { Fill = parent.Fill },
                "fill-opacity" => current with { FillOpacity = parent.FillOpacity },
                "fill-rule" => current with { FillRule = parent.FillRule },
                "clip-rule" => current with { ClipRule = parent.ClipRule },
                "stroke" => current with { Stroke = parent.Stroke },
                "stroke-opacity" => current with { StrokeOpacity = parent.StrokeOpacity },
                "stroke-width" => current with { StrokeWidth = parent.StrokeWidth },
                "stroke-linecap" => current with { StrokeLineCap = parent.StrokeLineCap },
                "stroke-linejoin" => current with { StrokeLineJoin = parent.StrokeLineJoin },
                "stroke-miterlimit" => current with { StrokeMiterLimit = parent.StrokeMiterLimit },
                "stroke-dasharray" => current with { StrokeDashArray = parent.StrokeDashArray },
                "stroke-dashoffset" => current with { StrokeDashOffset = parent.StrokeDashOffset },
                "color" => current with { Color = parent.Color },
                "visibility" => current with { Visible = parent.Visible },
                "opacity" => current with { Opacity = parent.Opacity },
                "clip-path" => current with { ClipPath = parent.ClipPath },
                "overflow" => current with { OverflowVisible = parent.OverflowVisible },
                "display" => current with { DisplayNone = parent.DisplayNone },

                // A presentation property the subset does not carry. The outcome below is
                // PropertyNotCarried and `result` is not read.
                _ => current,
            };

            return IsCarried(name)
                ? SvgDeclarationOutcome.Applied
                : SvgDeclarationOutcome.PropertyNotCarried;
        }

        switch (name)
        {
            case "fill":
            case "stroke":
                {
                    SvgPaint paint = SvgColors.ParsePaint(value);
                    if (paint.Kind == SvgPaintKind.Unrecognised)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = name == "fill" ? current with { Fill = paint } : current with { Stroke = paint };
                    return SvgDeclarationOutcome.Applied;
                }

            case "color":
                {
                    if (!SvgColors.TryParseColor(value, out Rgba color))
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { Color = color };
                    return SvgDeclarationOutcome.Applied;
                }

            case "fill-opacity":
            case "stroke-opacity":
            case "opacity":
                {
                    if (!TryParseOpacity(value, out double opacity))
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = name switch
                    {
                        "fill-opacity" => current with { FillOpacity = opacity },
                        "stroke-opacity" => current with { StrokeOpacity = opacity },
                        _ => current with { Opacity = opacity },
                    };

                    return SvgDeclarationOutcome.Applied;
                }

            case "fill-rule":
            case "clip-rule":
                {
                    IrFillRule? rule = keyword switch
                    {
                        "nonzero" => IrFillRule.Nonzero,
                        "evenodd" => IrFillRule.Evenodd,
                        _ => null,
                    };

                    if (rule is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = name == "fill-rule"
                        ? current with { FillRule = rule.Value }
                        : current with { ClipRule = rule.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-width":
                {
                    // SVG 1.1: a negative stroke-width is an error. Zero is legal and paints nothing.
                    if (!SvgNumbers.TryParseCoordinate(value, out double width) || width < 0)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeWidth = width };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-dashoffset":
                {
                    if (!SvgNumbers.TryParseCoordinate(value, out double offset))
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeDashOffset = offset };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-miterlimit":
                {
                    // SVG 1.1: values below 1 are an error.
                    if (!SvgNumbers.TryParseCoordinate(value, out double limit) || limit < 1)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeMiterLimit = limit };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-linecap":
                {
                    IrLineCap? cap = keyword switch
                    {
                        "butt" => IrLineCap.Butt,
                        "round" => IrLineCap.Round,
                        "square" => IrLineCap.Square,
                        _ => null,
                    };

                    if (cap is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeLineCap = cap.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-linejoin":
                {
                    IrLineJoin? join = keyword switch
                    {
                        "miter" => IrLineJoin.Miter,
                        "round" => IrLineJoin.Round,
                        "bevel" => IrLineJoin.Bevel,
                        _ => null,
                    };

                    if (join is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeLineJoin = join.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "stroke-dasharray":
                {
                    if (!TryParseDashArray(value, out double[]? dashes))
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { StrokeDashArray = dashes };
                    return SvgDeclarationOutcome.Applied;
                }

            case "visibility":
                {
                    // `collapse` is a third value SVG has and no table names, so it falls back rather
                    // than being read as a synonym for hidden.
                    bool? visible = keyword switch
                    {
                        "visible" => true,
                        "hidden" => false,
                        _ => null,
                    };

                    if (visible is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { Visible = visible.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "display":
                {
                    // `inline` is the initial value and a no-op; `none` removes the subtree. Every
                    // other display value is one no table names.
                    bool? none = keyword switch
                    {
                        "none" => true,
                        "inline" => false,
                        _ => null,
                    };

                    if (none is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { DisplayNone = none.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "overflow":
                {
                    bool? overflowVisible = keyword switch
                    {
                        "visible" => true,
                        "hidden" => false,
                        _ => null,
                    };

                    if (overflowVisible is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { OverflowVisible = overflowVisible.Value };
                    return SvgDeclarationOutcome.Applied;
                }

            case "clip-path":
                {
                    // `none` is carried — it is the initial value. A url(#…) is carried only as far as
                    // the reference: whether the referenced clipPath is the single axis-aligned rect
                    // the IR can express is the traversal's question, not this one's.
                    if (value.Equals("none", StringComparison.OrdinalIgnoreCase))
                    {
                        result = current with { ClipPath = null };
                        return SvgDeclarationOutcome.Applied;
                    }

                    string? fragment = SvgReferences.LocalFragment(value);
                    if (fragment is null)
                    {
                        return SvgDeclarationOutcome.ValueNotCarried;
                    }

                    result = current with { ClipPath = fragment };
                    return SvgDeclarationOutcome.Applied;
                }

            default:
                return SvgDeclarationOutcome.PropertyNotCarried;
        }
    }

    /// <summary>Whether the subset carries <paramref name="name"/> at all.</summary>
    /// <param name="name">The property name, lower-cased.</param>
    /// <returns>Whether a value for it can be applied.</returns>
    private static bool IsCarried(string name) => name is
        "fill" or "stroke" or "color" or "fill-opacity" or "stroke-opacity" or "opacity"
        or "fill-rule" or "clip-rule" or "stroke-width" or "stroke-dashoffset"
        or "stroke-miterlimit" or "stroke-linecap" or "stroke-linejoin" or "stroke-dasharray"
        or "visibility" or "display" or "overflow" or "clip-path";

    /// <summary>
    /// An opacity value: a number, clamped into <c>[0, 1]</c> — which SVG 1.1 §14.5 states for
    /// <c>opacity</c> and §11.4 for the fill and stroke ones. A percentage is CSS Color 4's
    /// addition and is a value no table names.
    /// </summary>
    private static bool TryParseOpacity(string value, out double opacity)
    {
        if (!SvgNumbers.TryParseCoordinate(value, out opacity))
        {
            opacity = 1.0;
            return false;
        }

        opacity = Math.Clamp(opacity, 0.0, 1.0);
        return true;
    }

    /// <summary>
    /// A <c>stroke-dasharray</c>: <c>none</c>, the empty list, or a list of non-negative user-unit
    /// lengths — with FS-01 §2.1.1's two normalisations applied, an odd count doubled and an
    /// all-zero list read as solid.
    /// </summary>
    private static bool TryParseDashArray(string value, out double[]? dashes)
    {
        dashes = null;

        if (value.Equals("none", StringComparison.OrdinalIgnoreCase) || value.Length == 0)
        {
            return true;
        }

        if (!SvgNumbers.TryParseNumberList(value, MaximumDashEntries, out double[] entries))
        {
            return false;
        }

        // SVG 1.1 section 11.4: a negative value is an error, and so is a list that sums to zero
        // — which this reads as §2.1.1's "an empty or none array is solid" rather than as a
        // refusal, because a zero-length dash draws the same solid line either way.
        double total = 0;
        foreach (double entry in entries)
        {
            if (entry < 0)
            {
                return false;
            }

            total += entry;
        }

        if (entries.Length == 0 || total == 0)
        {
            return true;
        }

        // An odd count repeats to make the on/off alternation come out, which is SVG 1.1's rule
        // and FS-01 §2.1.1's "odd counts doubled".
        if (entries.Length % 2 == 1)
        {
            double[] doubled = new double[entries.Length * 2];
            entries.CopyTo(doubled, 0);
            entries.CopyTo(doubled, entries.Length);
            entries = doubled;
        }

        dashes = entries;
        return true;
    }
}
