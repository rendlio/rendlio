using System.Text;

namespace Rendlio.Layout;

/// <summary>
/// The order Excel lists texts in on the buttons of a slicer (FS-03 §14.2): Windows' order of words, in which a
/// hyphen and an apostrophe count only where nothing else tells two texts apart, and an accent only after that.
/// </summary>
/// <remarks>
/// A table of its own, because the engine carries no culture data and a page may not depend on the machine it is made
/// on. It holds what was asked of Excel: the signs of ASCII, the digits, the Latin letters with their accents, the
/// Greek and the Russian ones, and the order of the scripts among each other. Within any other script it goes by the
/// number of the character, and <see cref="IsCertain"/> says that nobody asked.
/// </remarks>
internal sealed class SlicerOrder : IComparer<SlicerOrder.Word>
{
    // The signs in Excel's order. Digits follow them, and the letters follow the digits.
    private const string Signs = " !\"#$%&()*,./:;?@[\\]^_`{|}~+<=>";

    private const int Digits = 1 << 8;
    private const int Latin = 1 << 9;
    private const int Greek = 1 << 11;
    private const int Cyrillic = 1 << 13;

    // Of these only the place among the scripts is known, not the order of their letters.
    private const int Kana = 1 << 21;
    private const int Hebrew = 2 << 21;
    private const int Arabic = 3 << 21;
    private const int Hangul = 4 << 21;
    private const int Han = 5 << 21;
    private const int Elsewhere = 6 << 21;

    /// <summary>The most characters of a text that decide its place. Two that differ only behind them stand by their numbers.</summary>
    private const int MostCharacters = 1024;

    // A letter, and behind it the ones that differ from it by an accent alone.
    private static readonly string[] Accented =
    [
        "aàáâãäåāăą", "cçćĉċč", "dďđ", "eèéêëēĕėęě", "gĝğġģ", "hĥħ", "iìíîïĩīĭįı", "jĵ", "kķ", "lĺļľŀł", "nñńņň",
        "oòóôõöøōŏő", "rŕŗř", "sśŝşšș", "tţťŧț", "uùúûüũūŭůűų", "wŵ", "yýÿŷ", "zźżž",
        "αά", "εέ", "ηή", "ιίϊΐ", "οό", "υύϋΰ", "ωώ", "её",
    ];

    private static readonly Dictionary<char, (char Letter, byte Accent)> Letters = Accented
        .SelectMany(static group => group.Select((letter, at) => (letter, Base: group[0], Accent: (byte)at)))
        .ToDictionary(static one => one.letter, static one => (one.Base, one.Accent));

    private SlicerOrder()
    {
    }

    /// <summary>The one instance.</summary>
    internal static SlicerOrder Instance { get; } = new();

    /// <summary>Whether the order of two texts is one Excel was asked about.</summary>
    /// <param name="first">The one that stands first.</param>
    /// <param name="second">The one behind it.</param>
    /// <returns><see langword="false"/> when it rests on the number of a character.</returns>
    internal static bool IsCertain(Word first, Word second)
    {
        int at = first.Letters.AsSpan().CommonPrefixLength(second.Letters);
        if (at < first.Letters.Length && at < second.Letters.Length)
        {
            (int one, int other) = (first.Letters[at] >> 21, second.Letters[at] >> 21);
            return one != other ? Math.Max(one, other) < Elsewhere >> 21 : one == 0;
        }

        if (first.Letters.Length != second.Letters.Length)
        {
            return true;
        }

        at = first.Accents.AsSpan().CommonPrefixLength(second.Accents);
        return at == first.Accents.Length || first.Accents[at] == 0 || second.Accents[at] == 0;
    }

    /// <inheritdoc/>
    public int Compare(Word x, Word y)
    {
        int order = x.Letters.AsSpan().SequenceCompareTo(y.Letters);
        if (order == 0)
        {
            order = x.Accents.AsSpan().SequenceCompareTo(y.Accents);
        }

        if (order == 0)
        {
            order = x.Marks.AsSpan().SequenceCompareTo(y.Marks);
        }

        return order != 0 ? order : string.CompareOrdinal(x.Text, y.Text);
    }

    /// <summary>A text taken apart for the comparison, as far as it is looked at.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Its parts.</returns>
    internal static Word Read(string text)
    {
        int length = Math.Min(text.Length, MostCharacters);
        List<int> letters = new(length);
        List<byte> accents = new(length);
        List<byte> marks = new(length + 1) { 0 };
        foreach (Rune rune in text.AsSpan(0, length).EnumerateRunes())
        {
            if (!rune.IsBmp)
            {
                Add(Elsewhere + rune.Value);
                continue;
            }

            char character = char.ToLowerInvariant((char)rune.Value);
            switch (character)
            {
                case '\'':
                    marks[^1] = Math.Max(marks[^1], (byte)1);
                    break;

                case '-':
                    marks[^1] = 2;
                    break;

                case 'æ':
                    Add(Latin + 'a');
                    Add(Latin + 'e');
                    break;

                case 'œ':
                    Add(Latin + 'o');
                    Add(Latin + 'e');
                    break;

                case 'ß':
                    Add(Latin + 's');
                    Add(Latin + 's');
                    break;

                case 'þ':
                    Add(Latin + 't');
                    Add(Latin + 'h');
                    break;

                default:
                    (char letter, byte accent) = Letters.GetValueOrDefault(character, (character, (byte)0));
                    Add(Weight(letter), accent);
                    break;
            }
        }

        return new Word(text, [.. letters], [.. accents], [.. marks]);

        void Add(int weight, byte accent = 0)
        {
            letters.Add(weight);
            accents.Add(accent);
            marks.Add(0);
        }
    }

    private static int Weight(char character) => character switch
    {
        >= '0' and <= '9' => Digits + character - '0',
        >= 'a' and <= 'z' => Latin + character,
        >= 'α' and <= 'ω' => Greek + (character == 'ς' ? 'σ' : character) - 'α',
        >= 'а' and <= 'я' => Cyrillic + character - 'а',
        >= '\u3041' and <= '\u3096' => Kana + character,
        >= '\u30A1' and <= '\u30F6' => Kana + character - 0x60,
        >= '\u05D0' and <= '\u05EA' => Hebrew + character,
        >= '\u0620' and <= '\u06FF' => Arabic + character,
        >= '\uAC00' and <= '\uD7A3' => Hangul + character,
        >= '\u4E00' and <= '\u9FFF' => Han + character,
        _ => Signs.IndexOf(character, StringComparison.Ordinal) is >= 0 and int sign ? sign + 1 : Elsewhere + character,
    };

    /// <summary>A text as it is compared.</summary>
    /// <param name="Text">The text itself, which decides between two that Excel takes for the same.</param>
    /// <param name="Letters">What counts first: a number for each letter, digit or sign.</param>
    /// <param name="Accents">What counts second: the accent on each.</param>
    /// <param name="Marks">What counts last: before each, and at the end, an apostrophe (1) or a hyphen (2).</param>
    internal readonly record struct Word(string Text, int[] Letters, byte[] Accents, byte[] Marks);
}
