using System.Buffers;
using System.Text;

namespace Rendlio.Text;

/// <summary>
/// The characters that make Excel kern the letters beside them (FS-06 §6 step 5).
/// </summary>
/// <remarks>
/// <para>
/// Excel sets the text of a cell letter by letter, each at its own advance. A control character or one of the
/// signs below turns that off for the stretch it stands in — what one run has on one line in the run's own
/// face — and the pairs of that stretch are kerned. A line feed is one of them, in a cell that does not wrap.
/// </para>
/// <para>
/// <b>The list is a reading and not a rule.</b> Every sign that Calibri, Arial, Times New Roman or Segoe UI
/// holds outside the Han and Hangul blocks was printed between two letters in each of the four (Excel
/// 16.0.20625, 2026-12-31): the same ones kern in every face that has them. A range runs over what none of the
/// four has. No property of Unicode tells them apart: the dagger is among them and the bullet is not.
/// </para>
/// </remarks>
internal static class KerningSigns
{
    private static readonly (int First, int Last)[] Ranges =
    [
        (0x0000, 0x001F), (0x007F, 0x007F), (0x02B9, 0x02C6), (0x02CE, 0x02D7), (0x02DC, 0x02DC), (0x02DE, 0x02DE),
        (0x02E5, 0x02FF), (0x0374, 0x0375), (0x0384, 0x0385), (0x0387, 0x0387), (0x03F6, 0x03F6), (0x0485, 0x0486),
        (0x0531, 0x058F), (0x0750, 0x08FF), (0x10A0, 0x10FF), (0x19D0, 0x1CBF), (0x1FBD, 0x1FBD), (0x1FBF, 0x1FC1),
        (0x1FCD, 0x1FCF), (0x1FDD, 0x1FDF), (0x1FED, 0x1FEF), (0x1FFE, 0x1FFE), (0x200B, 0x200D), (0x2015, 0x2015),
        (0x2020, 0x2021), (0x2029, 0x2029), (0x203B, 0x203B), (0x2044, 0x2044), (0x2060, 0x206F), (0x207A, 0x207B),
        (0x208A, 0x208B), (0x2121, 0x2121), (0x2139, 0x2139), (0x2154, 0x2155), (0x215B, 0x215B), (0x215E, 0x215F),
        (0x218A, 0x2193), (0x2212, 0x2212), (0x221E, 0x221E), (0x2229, 0x2229), (0x2234, 0x2234), (0x2261, 0x2261),
        (0x2460, 0x253C), (0x25A0, 0x25A1), (0x25B2, 0x25B2), (0x25BC, 0x25BC), (0x25CB, 0x25CB), (0x25CF, 0x25CF),
        (0x263A, 0x263A), (0x2640, 0x2660), (0x2663, 0x266A), (0x266F, 0x277F), (0x2D00, 0x2D2D), (0x2E0E, 0x2E17),
        (0x2E19, 0x2E1B), (0x2E1E, 0x2E1F), (0x2E2A, 0x2E2D), (0x2E2F, 0x2E39), (0x2E3C, 0x2E41), (0xA4D0, 0xA629),
        (0xA700, 0xA721), (0xA788, 0xA78A), (0xAB5B, 0xAB5B), (0xAB6A, 0xAB6B), (0xFB13, 0xFB17), (0xFE58, 0xFE58),
        (0xFEFF, 0xFEFF),
    ];

    private static readonly SearchValues<char> Signs = SearchValues.Create(Listed());

    /// <summary>Where the signs of a run stand.</summary>
    /// <param name="text">The run's text as it is stored, control characters and all.</param>
    /// <returns>
    /// The place of each sign in the text <see cref="TextFilter.Filter"/> makes of it, in order. A control
    /// character that is dropped has a place of no length, between its neighbours. None at all for a run with a
    /// character outside the basic plane: an emoji leaves the whole run plain (measured).
    /// </returns>
    internal static IReadOnlyList<SignPlace> In(string text)
    {
        int first = text.AsSpan().IndexOfAny(Signs);
        if (first < 0 || text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0)
        {
            return [];
        }

        List<SignPlace> places = [];
        int filtered = first;
        for (int index = first; index < text.Length; index++)
        {
            int length = TextFilter.Drops(text[index]) ? 0 : 1;
            if (Signs.Contains(text[index]))
            {
                places.Add(new SignPlace(filtered, filtered + length));
            }

            filtered += length;
        }

        return places;
    }

    private static string Listed()
    {
        var all = new StringBuilder();
        foreach ((int first, int last) in Ranges)
        {
            for (int sign = first; sign <= last; sign++)
            {
                all.Append((char)sign);
            }
        }

        return all.ToString();
    }
}

/// <summary>Where one of <see cref="KerningSigns"/> stands in a run's filtered text.</summary>
/// <param name="Start">Its index, or that of the character after a dropped one.</param>
/// <param name="End">The index after it; <paramref name="Start"/> for a dropped one.</param>
internal readonly record struct SignPlace(int Start, int End);
