using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>One <c>use</c> expansion on the current path, for FS-01 §2.1.1's cycle refusal.</summary>
/// <param name="Element">The element being instantiated.</param>
/// <param name="Rest">The expansions above it, or <see langword="null"/> at the top.</param>
internal sealed record SvgUseChain(SvgElement Element, SvgUseChain? Rest)
{
    /// <summary>Whether <paramref name="element"/> is already being instantiated on this path.</summary>
    /// <param name="element">The candidate.</param>
    /// <returns>Whether following the reference would close a cycle.</returns>
    internal bool Contains(SvgElement element)
    {
        for (SvgUseChain? link = this; link is not null; link = link.Rest)
        {
            if (ReferenceEquals(link.Element, element))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// The walker's geometry and cascade halves: FS-01 §2.1.1's basic shapes converted to path
/// segments, and SVG 1.1 §6.4's cascade order applied to one element.
/// </summary>
internal sealed partial class SvgWalker
{
    // ---------------------------------------------------------------- shapes

    private bool BuildPath(SvgElement element, SvgPathBuilder builder)
    {
        string? d = element.Attribute("d");
        if (d is null)
        {
            // SVG 1.1 section 8.2: a path with no `d` has no geometry, which is not an error and
            // draws nothing.
            return false;
        }

        if (SvgPathData.TryParse(d, builder))
        {
            return true;
        }

        // A malformed `d` is NOT half-drawn. SVG's own error handling renders the prefix up to the
        // error, which would leave a hole with nothing in the report to say so; section 2.1.1's
        // closing rule puts a value no table names on the not-carried path instead.
        Refuse(SvgConstructs.PathData, element.Path);
        return false;
    }

    private bool BuildRect(SvgElement element, SvgPathBuilder builder)
    {
        if (!TryLength(element, "x", 0, out double x)
            || !TryLength(element, "y", 0, out double y)
            || !TryLength(element, "width", 0, out double width)
            || !TryLength(element, "height", 0, out double height))
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        // SVG 1.1 section 9.2: a negative width or height is an error; zero disables rendering.
        if (width < 0 || height < 0)
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        if (width == 0 || height == 0)
        {
            return false;
        }

        if (!TryCornerRadii(element, width, height, out double rx, out double ry))
        {
            return false;
        }

        if (rx == 0 || ry == 0)
        {
            builder.MoveTo(x, y);
            builder.LineTo(x + width, y);
            builder.LineTo(x + width, y + height);
            builder.LineTo(x, y + height);
            builder.Close();
            return true;
        }

        // SVG 1.1 section 9.2's equivalent path, corner by corner, each a quarter of an
        // axis-aligned ellipse split by section 2.1.1's arc rule like every other arc here.
        const double quarter = Math.PI / 2;

        builder.MoveTo(x + rx, y);
        builder.LineTo(x + width - rx, y);
        builder.CornerArc(x + width - rx, y + ry, rx, ry, -quarter, x + width, y + ry);
        builder.LineTo(x + width, y + height - ry);
        builder.CornerArc(x + width - rx, y + height - ry, rx, ry, 0, x + width - rx, y + height);
        builder.LineTo(x + rx, y + height);
        builder.CornerArc(x + rx, y + height - ry, rx, ry, quarter, x, y + height - ry);
        builder.LineTo(x, y + ry);
        builder.CornerArc(x + rx, y + ry, rx, ry, Math.PI, x + rx, y);
        builder.Close();
        return true;
    }

    /// <summary>
    /// SVG 1.1 §9.2's auto-rounding rules: one radius supplies the other, both are clamped to half
    /// the side they run along, and a zero in either makes the corners square.
    /// </summary>
    private bool TryCornerRadii(SvgElement element, double width, double height, out double rx, out double ry)
    {
        rx = 0;
        ry = 0;

        string? rxText = element.Attribute("rx");
        string? ryText = element.Attribute("ry");

        if (rxText is null && ryText is null)
        {
            return true;
        }

        if (!TryLength(element, "rx", double.NaN, out double declaredX)
            || !TryLength(element, "ry", double.NaN, out double declaredY))
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        // "auto" in SVG 2 and an error in SVG 1.1; either way a negative radius is a value no table
        // names, so it falls back rather than being silently clamped to zero.
        if (declaredX < 0 || declaredY < 0)
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        rx = double.IsNaN(declaredX) ? declaredY : declaredX;
        ry = double.IsNaN(declaredY) ? declaredX : declaredY;

        rx = Math.Min(rx, width / 2);
        ry = Math.Min(ry, height / 2);
        return true;
    }

    private bool BuildEllipse(SvgElement element, SvgPathBuilder builder)
    {
        bool circle = element.Name.Equals("circle", StringComparison.Ordinal);

        if (!TryLength(element, "cx", 0, out double cx) || !TryLength(element, "cy", 0, out double cy))
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        double rx;
        double ry;
        if (circle)
        {
            if (!TryLength(element, "r", 0, out double r))
            {
                Refuse(element.Name, element.Path);
                return false;
            }

            rx = r;
            ry = r;
        }
        else if (!TryLength(element, "rx", 0, out rx) || !TryLength(element, "ry", 0, out ry))
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        // SVG 1.1 sections 9.3-9.4: a negative radius is an error; zero disables rendering.
        if (rx < 0 || ry < 0)
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        if (rx == 0 || ry == 0)
        {
            return false;
        }

        builder.Ellipse(cx, cy, rx, ry);
        return true;
    }

    private bool BuildLine(SvgElement element, SvgPathBuilder builder)
    {
        if (!TryLength(element, "x1", 0, out double x1)
            || !TryLength(element, "y1", 0, out double y1)
            || !TryLength(element, "x2", 0, out double x2)
            || !TryLength(element, "y2", 0, out double y2))
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        builder.MoveTo(x1, y1);
        builder.LineTo(x2, y2);
        return true;
    }

    private bool BuildPolygon(SvgElement element, SvgPathBuilder builder)
    {
        string? text = element.Attribute("points");
        if (text is null)
        {
            return false;
        }

        // Bounded by what is left of the segment budget: a list longer than that could not be
        // emitted anyway, and refusing it here keeps the allocation bounded too.
        int maximum = Math.Max(2, Math.Min(int.MaxValue / 2, _segmentBudget) * 2);
        if (!SvgNumbers.TryParseNumberList(text, maximum, out double[] values) || values.Length % 2 != 0)
        {
            Refuse(element.Name, element.Path);
            return false;
        }

        if (values.Length < 4)
        {
            // SVG 1.1 sections 9.6-9.7: fewer than two points draws nothing.
            return false;
        }

        builder.MoveTo(values[0], values[1]);
        for (int i = 2; i < values.Length; i += 2)
        {
            builder.LineTo(values[i], values[i + 1]);
        }

        if (element.Name.Equals("polygon", StringComparison.Ordinal))
        {
            builder.Close();
        }

        return true;
    }

    // ---------------------------------------------------------------- cascade

    /// <summary>
    /// SVG 1.1 §6.4's cascade, in order: presentation attributes, then <c>&lt;style&gt;</c> rules by
    /// specificity and then source order, then the <c>style</c> attribute — and last, outside the
    /// cascade entirely, §2.1.1's <c>MsftOfcThm_*</c> theme hook, which Excel resolves against the
    /// workbook theme whatever the file declared.
    /// </summary>
    private SvgComputedStyle ComputeStyle(SvgElement element, SvgComputedStyle parent)
    {
        SvgComputedStyle style = parent.Inherit();

        foreach (SvgAttribute attribute in element.Attributes)
        {
            // Not a presentation property: a structural attribute (`d`, `cx`, `points`), an
            // identifier (`id`, `class`), or someone else's (`data-name`). None carries paint or
            // geometry the cascade decides, so none is reported -- the same principle section
            // 2.1.1's first exception states for elements. FS-01 OPEN-44 carries the census.
            if (!SvgProperties.IsPresentationProperty(attribute.Name))
            {
                continue;
            }

            if (!ApplyDeclaration(element, attribute.Name, attribute.Value.Trim(), parent, ref style))
            {
                return style;
            }
        }

        if (_rules.Count > 0 && !ApplyRules(element, parent, ref style))
        {
            return style;
        }

        if (element.Attribute("style") is string inline)
        {
            if (!SvgCss.TryParseDeclarations(inline, out List<SvgDeclaration> declarations))
            {
                Refuse(SvgConstructs.StyleAttribute, element.Path);
                return style;
            }

            foreach (SvgDeclaration declaration in declarations)
            {
                if (!ApplyDeclaration(element, declaration.Name, declaration.Value, parent, ref style))
                {
                    return style;
                }
            }
        }

        return ApplyThemeHooks(element, style);
    }

    /// <summary>
    /// Resolves <c>display</c> alone, in cascade order, <b>without refusing anything</b> — for the
    /// one caller that has to know whether an element is hidden before it decides that the element
    /// is not carried.
    /// </summary>
    /// <remarks>
    /// <para><b>Why not <see cref="ComputeStyle"/>.</b> The full cascade takes §2.1.1's closing
    /// rule on the first presentation property outside the subset, and the elements this is called
    /// for — <c>text</c>, <c>filter</c>, a gradient — are precisely the ones that carry such
    /// properties. Running it first would answer a different question and answer it wrongly twice:
    /// <c>&lt;text font-size="12"&gt;</c> would name <c>font-size</c> as the not-carried construct
    /// where the table names <c>text</c>, and <c>&lt;text display="none" font-size="12"&gt;</c>
    /// would fall the picture back even though the author hid it.</para>
    /// <para><b>The three levels are SVG 1.1 §6.4's, in its order</b> — presentation attribute,
    /// then matching rules by specificity and then source order, then the <c>style</c> attribute —
    /// so a <c>display</c> set by any of them is seen. A <c>style</c> attribute this front cannot
    /// parse is simply not consulted here; <see cref="ComputeStyle"/> still refuses it for every
    /// element that reaches the cascade, so nothing is swallowed.</para>
    /// <para><c>display</c> is <b>not</b> inherited, so the element's own initial value is
    /// <c>inline</c> whatever the parent holds; <c>inherit</c> is the one spelling that reaches for
    /// the parent's, which is why <paramref name="parent"/> is taken at all.</para>
    /// </remarks>
    /// <param name="element">The element.</param>
    /// <param name="parent">The parent's computed style, which <c>display: inherit</c> reads.</param>
    /// <returns>Whether the element computes to <c>display: none</c>.</returns>
    private bool DeclaresDisplayNone(SvgElement element, SvgComputedStyle parent)
    {
        bool hidden = false;

        foreach (SvgAttribute attribute in element.Attributes)
        {
            if (attribute.Name.Equals(DisplayProperty, StringComparison.Ordinal))
            {
                hidden = IsDisplayNone(attribute.Value.Trim(), parent);
            }
        }

        if (_rules.Count > 0)
        {
            IOrderedEnumerable<SvgRule> matched = _rules
                .Where(rule => SvgCss.Matches(rule.Selector, element.Name, element.Id, element.Classes))
                .OrderBy(rule => rule.Selector.Specificity)
                .ThenBy(rule => rule.Order);

            foreach (SvgRule rule in matched)
            {
                foreach (SvgDeclaration declaration in rule.Declarations)
                {
                    if (declaration.Name.Equals(DisplayProperty, StringComparison.Ordinal))
                    {
                        hidden = IsDisplayNone(declaration.Value, parent);
                    }
                }
            }
        }

        if (element.Attribute("style") is string inline
            && SvgCss.TryParseDeclarations(inline, out List<SvgDeclaration> declarations))
        {
            foreach (SvgDeclaration declaration in declarations)
            {
                if (declaration.Name.Equals(DisplayProperty, StringComparison.Ordinal))
                {
                    hidden = IsDisplayNone(declaration.Value, parent);
                }
            }
        }

        return hidden;
    }

    /// <summary>The <c>display</c> property name, as both levels of the cascade spell it.</summary>
    private const string DisplayProperty = "display";

    /// <summary>One <c>display</c> value, resolved the way <c>SvgProperties</c> resolves it.</summary>
    /// <param name="value">The declaration value, trimmed.</param>
    /// <param name="parent">The parent's style, for <c>inherit</c>.</param>
    /// <returns>Whether it computes to <c>none</c>.</returns>
    private static bool IsDisplayNone(string value, SvgComputedStyle parent) =>
        value.Equals("inherit", StringComparison.OrdinalIgnoreCase)
            ? parent.DisplayNone
            : value.Equals("none", StringComparison.OrdinalIgnoreCase);

    private bool ApplyRules(SvgElement element, SvgComputedStyle parent, ref SvgComputedStyle style)
    {
        // Ordered by specificity and then by source position, which is SVG 1.1 section 6.4's
        // "later over earlier at equal specificity". OrderBy is stable, so Order alone would do;
        // it is named anyway because the tie-break is the rule rather than an implementation detail.
        IOrderedEnumerable<SvgRule> matched = _rules
            .Where(rule => SvgCss.Matches(rule.Selector, element.Name, element.Id, element.Classes))
            .OrderBy(rule => rule.Selector.Specificity)
            .ThenBy(rule => rule.Order);

        foreach (SvgRule rule in matched)
        {
            foreach (SvgDeclaration declaration in rule.Declarations)
            {
                if (!ApplyDeclaration(element, declaration.Name, declaration.Value, parent, ref style))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool ApplyDeclaration(
        SvgElement element,
        string name,
        string value,
        SvgComputedStyle parent,
        ref SvgComputedStyle style)
    {
        SvgDeclarationOutcome outcome =
            SvgProperties.Apply(style, parent, name, value, out SvgComputedStyle applied);

        switch (outcome)
        {
            case SvgDeclarationOutcome.Applied:
                style = applied;
                return true;

            case SvgDeclarationOutcome.NotAProperty:
                return true;

            default:
                // Both remaining outcomes are section 2.1.1's closing rule: a presentation property
                // outside the subset, or a value no table names. Either way the construct is named
                // by the property, which is what W4105's {construct} carries.
                Refuse(name, element.Path);
                return false;
        }
    }

    private SvgComputedStyle ApplyThemeHooks(SvgElement element, SvgComputedStyle style)
    {
        foreach (string className in element.Classes)
        {
            SvgThemeHookResult hook = SvgThemeHook.Resolve(className, _theme);

            switch (hook.Outcome)
            {
                case SvgThemeHookOutcome.Resolved:
                    {
                        var paint = new SvgPaint(SvgPaintKind.Color, hook.Color);
                        style = hook.Stroke ? style with { Stroke = paint } : style with { Fill = paint };
                        break;
                    }

                case SvgThemeHookOutcome.UnresolvedTransform:
                    // Inside the grammar, outside what the rule resolves: the declared value is
                    // painted, WITH an entry, because a fallback nothing read back is a deviation
                    // this engine owns rather than assumes away. FS-01 OPEN-40.
                    Approximate(className, element.Path);
                    break;

                case SvgThemeHookOutcome.UnknownSlot:
                case SvgThemeHookOutcome.NotAHook:
                default:
                    break;
            }
        }

        return style;
    }

    // ---------------------------------------------------------------- clipping

    /// <summary>
    /// §2.1.1: "a <c>clipPath</c> whose content is <b>not</b> a single axis-aligned <c>rect</c>" is
    /// not carried; a single axis-aligned rect becomes a <c>clipRect</c>, exact.
    /// </summary>
    private bool TryClipRect(string fragment, SvgAffine ctm, out IrRect clip)
    {
        clip = default;

        if (!_document.ById.TryGetValue(fragment, out SvgElement? clipPath)
            || !clipPath.Name.Equals("clipPath", StringComparison.Ordinal))
        {
            return false;
        }

        // objectBoundingBox units would make the rectangle a function of the clipped element's own
        // bounds, which is a value no table names.
        string? units = clipPath.Attribute("clipPathUnits");
        if (units is not null && !units.Equals("userSpaceOnUse", StringComparison.Ordinal))
        {
            return false;
        }

        SvgElement? rect = null;
        foreach (SvgElement child in clipPath.Children)
        {
            if (child.Name is "title" or "desc" or "metadata")
            {
                continue;
            }

            if (rect is not null)
            {
                return false;
            }

            rect = child;
        }

        if (rect is null
            || !rect.Name.Equals("rect", StringComparison.Ordinal)
            || IsRounded(rect))
        {
            return false;
        }

        SvgAffine rectCtm = ctm;
        if (!TryTransformOf(clipPath, ref rectCtm) || !TryTransformOf(rect, ref rectCtm))
        {
            return false;
        }

        if (!SvgNumbers.TryParseCoordinate(rect.Attribute("x") ?? "0", out double x)
            || !SvgNumbers.TryParseCoordinate(rect.Attribute("y") ?? "0", out double y)
            || !SvgNumbers.TryParseCoordinate(rect.Attribute("width") ?? "0", out double width)
            || !SvgNumbers.TryParseCoordinate(rect.Attribute("height") ?? "0", out double height)
            || width < 0
            || height < 0)
        {
            return false;
        }

        return TryAxisAlignedRect(rectCtm, x, y, width, height, out clip);
    }

    private static bool IsRounded(SvgElement rect)
    {
        string[] radii = ["rx", "ry"];
        foreach (string name in radii)
        {
            string? text = rect.Attribute(name);
            if (text is not null && (!SvgNumbers.TryParseCoordinate(text, out double radius) || radius != 0))
            {
                return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- helpers

    private bool TryOwnTransform(SvgElement element, ref SvgAffine ctm)
    {
        if (TryTransformOf(element, ref ctm))
        {
            return true;
        }

        Refuse("transform", element.Path);
        return false;
    }

    private static bool TryTransformOf(SvgElement element, ref SvgAffine ctm)
    {
        string? text = element.Attribute("transform");
        if (text is null)
        {
            return true;
        }

        if (!SvgTransforms.TryParse(text, out SvgAffine transform))
        {
            return false;
        }

        ctm = SvgAffine.Concat(ctm, transform);
        return true;
    }

    /// <summary>
    /// One geometric attribute, or <paramref name="fallback"/> when it is absent. A unit suffix or
    /// a percentage answers <see langword="false"/>: no table names one, so the caller refuses.
    /// </summary>
    private static bool TryLength(SvgElement element, string name, double fallback, out double value)
    {
        string? text = element.Attribute(name);
        if (text is null)
        {
            value = fallback;
            return true;
        }

        return SvgNumbers.TryParseCoordinate(text, out value);
    }

    /// <summary>
    /// Whether a rectangle stays a rectangle under <paramref name="ctm"/>, and what it becomes.
    /// </summary>
    /// <remarks>
    /// A rectangle survives an affine map iff the map is axis-preserving or axis-swapping: either
    /// both shear terms vanish, or both scale terms do. Tested on the matrix rather than on the four
    /// mapped corners, because the corners of a degenerate rectangle satisfy the corner test under
    /// maps that would shear a real one.
    /// </remarks>
    private static bool TryAxisAlignedRect(
        SvgAffine ctm,
        double x,
        double y,
        double width,
        double height,
        out IrRect rect)
    {
        rect = default;

        double magnitude = Math.Max(
            Math.Max(Math.Abs(ctm.A), Math.Abs(ctm.B)),
            Math.Max(Math.Abs(ctm.C), Math.Abs(ctm.D)));
        double tolerance = magnitude * AxisAlignmentTolerance;

        bool preserving = Math.Abs(ctm.B) <= tolerance && Math.Abs(ctm.C) <= tolerance;
        bool swapping = Math.Abs(ctm.A) <= tolerance && Math.Abs(ctm.D) <= tolerance;

        if (!preserving && !swapping)
        {
            return false;
        }

        (double x0, double y0) = ctm.Apply(x, y);
        (double x1, double y1) = ctm.Apply(x + width, y + height);

        // The same arithmetic hazard SvgPathBuilder.Emit guards, on the one other route a mapped
        // coordinate reaches the IR by: a corner out of range here would travel as an IrClipRectOp
        // rather than as a path segment. Refusing is the caller's not-carried path, which every
        // `false` from this method already takes.
        if (!PageReach.Holds(x0) || !PageReach.Holds(y0) || !PageReach.Holds(x1) || !PageReach.Holds(y1))
        {
            return false;
        }

        rect = new IrRect(
            Math.Min(x0, x1),
            Math.Min(y0, y1),
            Math.Abs(x1 - x0),
            Math.Abs(y1 - y0));
        return true;
    }

    private static IrRect Intersect(IrRect a, IrRect b)
    {
        double left = Math.Max(a.X, b.X);
        double top = Math.Max(a.Y, b.Y);
        double right = Math.Min(a.X + a.W, b.X + b.W);
        double bottom = Math.Min(a.Y + a.H, b.Y + b.H);

        return new IrRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    private static IrRect? Union(List<IrRect> rectangles)
    {
        if (rectangles.Count == 0)
        {
            return null;
        }

        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;

        foreach (IrRect rectangle in rectangles)
        {
            left = Math.Min(left, rectangle.X);
            top = Math.Min(top, rectangle.Y);
            right = Math.Max(right, rectangle.X + rectangle.W);
            bottom = Math.Max(bottom, rectangle.Y + rectangle.H);
        }

        return new IrRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Whether any two of the boxes intersect — §2.1.1's conservative overlap test for the
    /// group-opacity row.
    /// </summary>
    /// <remarks>
    /// A sweep along x rather than every pair, so an icon with a thousand siblings costs a sort
    /// and not half a million comparisons. The comparison budget is the second bound: past it the
    /// answer is "overlapping", which §2.1.1 makes the safe direction by construction.
    /// </remarks>
    private static bool AnyOverlap(List<IrRect> boxes)
    {
        IrRect[] sorted = [.. boxes];
        Array.Sort(sorted, static (left, right) => left.X.CompareTo(right.X));

        var active = new List<IrRect>();
        int comparisons = 0;

        foreach (IrRect box in sorted)
        {
            active.RemoveAll(other => other.X + other.W < box.X);

            foreach (IrRect other in active)
            {
                if (++comparisons > MaximumOverlapComparisons)
                {
                    return true;
                }

                if (other.Y <= box.Y + box.H && box.Y <= other.Y + other.H)
                {
                    return true;
                }
            }

            active.Add(box);
        }

        return false;
    }
}
