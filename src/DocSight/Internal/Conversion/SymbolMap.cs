using System.Buffers.Text;
using System.Text;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

/// <summary>
/// Maps the code of a <c>w:sym</c> element to a Unicode character for the Symbol and Wingdings
/// fonts (MD-INL-08). The tables hold the codes that occur in bullets, arrows, check marks and
/// mathematical text. A code that is not in a table has no mapping and DocSight drops it.
/// </summary>
internal static class SymbolMap
{
    // Adobe Symbol encoding, code 0x20 to 0xFF, as Unicode scalar values. Zero means unmapped.
    private static readonly int[] s_symbol = BuildSymbol();

    /// <summary>Looks up a symbol.</summary>
    /// <param name="rawFont">The raw value of <c>w:font</c>.</param>
    /// <param name="rawHexCode">The raw value of <c>w:char</c>, four hexadecimal digits.</param>
    /// <param name="rune">The character.</param>
    /// <returns><see langword="false"/> for an unknown font or code.</returns>
    public static bool TryMap(ReadOnlySpan<byte> rawFont, ReadOnlySpan<byte> rawHexCode, out Rune rune)
    {
        ReadOnlySpan<byte> font = OoxmlValues.Decoded(rawFont);
        ReadOnlySpan<byte> hexCode = OoxmlValues.Decoded(rawHexCode);
        rune = default;
        if (!Utf8Parser.TryParse(hexCode, out uint code, out int consumed, 'x') || consumed != hexCode.Length)
        {
            return false;
        }

        // Word stores the code in the private-use range F000 to F0FF, and some producers write the plain byte.
        if (code is not (<= 0xFF or (>= 0xF000 and <= 0xF0FF)))
        {
            return false;
        }

        int low = (int)(code & 0xFF);
        int value = 0;
        if (Ascii.EqualsIgnoreCase(font, "Symbol"u8) && low >= 0x20)
        {
            value = s_symbol[low - 0x20];
        }
        else if (Ascii.EqualsIgnoreCase(font, "Wingdings"u8))
        {
            value = Wingdings(low);
        }

        if (value == 0)
        {
            return false;
        }

        rune = new Rune(value);
        return true;
    }

    private static int Wingdings(int code) => code switch
    {
        0x4A => 0x263A,
        0x4C => 0x2639,
        0x6C => 0x25CF,
        0x6E => 0x25A0,
        0x71 => 0x2751,
        0x76 => 0x2756,
        0xA7 => 0x25AA,
        0xA8 => 0x25FB,
        0xD8 => 0x27A2,
        0xE0 => 0x2794,
        0xFB => 0x2717,
        0xFC => 0x2713,
        0xFE => 0x2611,
        _ => 0,
    };

    private static int[] BuildSymbol()
    {
        var table = new int[0xE0];
        void Set(int code, int value) => table[code - 0x20] = value;

        // Punctuation and digits that map to themselves.
        foreach (int code in "!#%&()+,./0123456789:;<=>?[]_{|}"u8)
        {
            Set(code, code);
        }

        Set(0x20, 0x20);
        Set(0x22, 0x2200);
        Set(0x24, 0x2203);
        Set(0x27, 0x220B);
        Set(0x2A, 0x2217);
        Set(0x2D, 0x2212);
        Set(0x40, 0x2245);
        Set(0x5C, 0x2234);
        Set(0x5E, 0x22A5);
        Set(0x7E, 0x223C);

        // Greek capital letters A to Z, then small letters a to z.
        int[] capitals = [0x391, 0x392, 0x3A7, 0x394, 0x395, 0x3A6, 0x393, 0x397, 0x399, 0x3D1, 0x39A, 0x39B, 0x39C, 0x39D, 0x39F, 0x3A0, 0x398, 0x3A1, 0x3A3, 0x3A4, 0x3A5, 0x3C2, 0x3A9, 0x39E, 0x3A8, 0x396];
        int[] small = [0x3B1, 0x3B2, 0x3C7, 0x3B4, 0x3B5, 0x3C6, 0x3B3, 0x3B7, 0x3B9, 0x3D5, 0x3BA, 0x3BB, 0x3BC, 0x3BD, 0x3BF, 0x3C0, 0x3B8, 0x3C1, 0x3C3, 0x3C4, 0x3C5, 0x3D6, 0x3C9, 0x3BE, 0x3C8, 0x3B6];
        for (int i = 0; i < 26; i++)
        {
            Set(0x41 + i, capitals[i]);
            Set(0x61 + i, small[i]);
        }

        AddSymbols(table);
        return table;
    }

    private static void AddSymbols(int[] table)
    {
        void Set(int code, int value) => table[code - 0x20] = value;

        Set(0xA3, 0x2264);
        Set(0xA5, 0x221E);
        Set(0xA7, 0x2663);
        Set(0xA8, 0x2666);
        Set(0xA9, 0x2665);
        Set(0xAA, 0x2660);
        Set(0xAB, 0x2194);
        Set(0xAC, 0x2190);
        Set(0xAD, 0x2191);
        Set(0xAE, 0x2192);
        Set(0xAF, 0x2193);
        Set(0xB0, 0xB0);
        Set(0xB1, 0xB1);
        Set(0xB2, 0x2033);
        Set(0xB3, 0x2265);
        Set(0xB4, 0xD7);
        Set(0xB5, 0x221D);
        Set(0xB6, 0x2202);
        Set(0xB7, 0x2022);
        Set(0xB8, 0xF7);
        Set(0xB9, 0x2260);
        Set(0xBA, 0x2261);
        Set(0xBB, 0x2248);
        Set(0xBC, 0x2026);
        Set(0xC5, 0x2295);
        Set(0xC6, 0x2205);
        Set(0xC7, 0x2229);
        Set(0xC8, 0x222A);
        Set(0xCE, 0x2208);
        Set(0xD1, 0x2207);
        Set(0xD5, 0x220F);
        Set(0xD6, 0x221A);
        Set(0xD7, 0x22C5);
        Set(0xD9, 0x2227);
        Set(0xDA, 0x2228);
        Set(0xDB, 0x21D4);
        Set(0xDC, 0x21D0);
        Set(0xDE, 0x21D2);
        Set(0xE5, 0x2211);
        Set(0xF2, 0x222B);
    }
}
