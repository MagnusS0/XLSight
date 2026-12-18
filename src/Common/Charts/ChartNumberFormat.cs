using System.Buffers.Text;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Sight.Common.Charts;

/// <summary>
/// The number format of a chart value (<c>c:formatCode</c>), as far as <see cref="ChartReader"/> applies it: <c>General</c>, and a plain number with
/// fixed decimals, a thousands separator, a percent sign and literal text in quotes before or after. Any other code is not understood, and the
/// stored text stays as it is. The culture is the invariant one.
/// </summary>
/// <remarks>
/// <para>
/// <c>General</c> is the shortest text that reads back as the same double, without an exponent for exponents from -10 to 20.
/// A fixed format rounds the value to 15 significant digits first, as a worksheet does, and then to the decimals, half away from zero.
/// A percent format multiplies by 100 before it rounds. The minus sign comes first, before a literal prefix.
/// </para>
/// <para>
/// A parsed format holds the places of its literals in the code, so a caller keeps the code bytes next to it.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal readonly struct ChartNumberFormat
{
    /// <summary>The longest format code that is parsed, in bytes.</summary>
    public const int MaxCodeBytes = 128;

    private const int MaxDecimals = 15;
    private const int MinGeneralExponent = -10;
    private const int MaxGeneralExponent = 20;

    private readonly byte _kind;
    private readonly byte _decimals;
    private readonly bool _grouping;
    private readonly bool _percent;
    private readonly byte _prefixStart;
    private readonly byte _prefixLength;
    private readonly byte _suffixStart;
    private readonly byte _suffixLength;

    private ChartNumberFormat(byte kind, byte decimals, bool grouping, bool percent, (int Start, int Length) prefix, (int Start, int Length) suffix)
    {
        (_kind, _decimals, _grouping, _percent) = (kind, decimals, grouping, percent);
        (_prefixStart, _prefixLength, _suffixStart, _suffixLength) = ((byte)prefix.Start, (byte)prefix.Length, (byte)suffix.Start, (byte)suffix.Length);
    }

    /// <summary>The format <c>General</c>, which a number has when its cache names no code.</summary>
    public static ChartNumberFormat General { get; } = new(1, 0, false, false, default, default);

    /// <summary>Gets a value indicating whether the format is understood. The default value is not.</summary>
    public bool IsKnown => _kind != 0;

    /// <summary>Gets a short name for the rule that the format applies: <c>general</c>, or the shape of a number format. It is for measurements and tests.</summary>
    public string Rule => _kind switch
    {
        0 => "none",
        1 => "general",
        _ => string.Create(CultureInfo.InvariantCulture, $"{(_grouping ? "grouped" : "plain")}-{_decimals}{(_percent ? "-percent" : string.Empty)}{(_prefixLength + _suffixLength > 0 ? "-literal" : string.Empty)}"),
    };

    /// <summary>Parses a format code.</summary>
    /// <param name="code">The code, as the part spells it.</param>
    /// <returns>The format, or the default value (not known) when the code is one that is not applied.</returns>
    public static ChartNumberFormat Parse(ReadOnlySpan<byte> code)
    {
        if (code.Length is 0 or > MaxCodeBytes)
        {
            return default;
        }

        if (System.Text.Ascii.EqualsIgnoreCase(code, "general"u8))
        {
            return General;
        }

        int position = 0;
        if (!SkipLiterals(code, ref position, out int prefixLength))
        {
            return default;
        }

        bool grouping = code[position..].StartsWith("#,##0"u8);
        position += grouping ? 5 : 0;
        if (!grouping)
        {
            if (position >= code.Length || code[position] != (byte)'0')
            {
                return default;
            }

            position++;
        }

        int decimals = 0;
        if (position < code.Length && code[position] == (byte)'.')
        {
            position++;
            while (position < code.Length && code[position] == (byte)'0')
            {
                (position, decimals) = (position + 1, decimals + 1);
            }

            if (decimals is 0 or > MaxDecimals)
            {
                return default;
            }
        }

        bool percent = position < code.Length && code[position] == (byte)'%';
        position += percent ? 1 : 0;
        int suffixStart = position;
        if (!SkipLiterals(code, ref position, out int suffixLength) || position != code.Length)
        {
            return default;
        }

        return new ChartNumberFormat(2, (byte)decimals, grouping, percent, (0, prefixLength), (suffixStart, suffixLength));
    }

    // Reads the quoted texts at the position. The text of a literal has no control character: it is written into a cell.
    private static bool SkipLiterals(ReadOnlySpan<byte> code, ref int position, out int length)
    {
        int start = position;
        while (position < code.Length && code[position] == (byte)'"')
        {
            int close = code[(position + 1)..].IndexOf((byte)'"');
            if (close < 0)
            {
                length = 0;
                return false;
            }

            foreach (byte b in code.Slice(position + 1, close))
            {
                if (b < 0x20 || b == 0x7F)
                {
                    length = 0;
                    return false;
                }
            }

            position += close + 2;
        }

        length = position - start;
        return true;
    }

    /// <summary>Writes a value in this format.</summary>
    /// <param name="value">The value.</param>
    /// <param name="code">The code that this format was parsed from.</param>
    /// <param name="destination">The room for the text.</param>
    /// <param name="written">The bytes written.</param>
    /// <returns><see langword="false"/> when the format is not known, the value is out of range, or the text does not fit.</returns>
    public bool TryFormat(double value, ReadOnlySpan<byte> code, Span<byte> destination, out int written)
    {
        written = 0;
        return _kind switch
        {
            1 => TryFormatGeneral(value, destination, out written),
            2 => TryFormatNumber(value, code, destination, out written),
            _ => false,
        };
    }

    private bool TryFormatNumber(double value, ReadOnlySpan<byte> code, Span<byte> destination, out int written)
    {
        written = 0;
        double magnitude = Math.Abs(value);
        if (!double.IsFinite(value) || magnitude >= (_percent ? 1e20 : 1e27))
        {
            return false;
        }

        // Round to 15 significant digits first, as the cell of a worksheet does. A cast to decimal rounds so on .NET 10 but is exact
        // from .NET 11, so the rounding is done here through the text.
        Span<char> significant = stackalloc char[32];
        if (!magnitude.TryFormat(significant, out int significantLength, "E14", CultureInfo.InvariantCulture)
            || !decimal.TryParse(significant[..significantLength], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number))
        {
            return false;
        }

        number = Math.Round(_percent ? number * 100m : number, _decimals, MidpointRounding.AwayFromZero);
        int length = 0;
        if (value < 0 && number != 0m)
        {
            if (destination.IsEmpty)
            {
                return false;
            }

            destination[length++] = (byte)'-';
        }

        if (!AppendLiterals(code.Slice(_prefixStart, _prefixLength), destination, ref length))
        {
            return false;
        }

        Span<char> format = stackalloc char[3];
        int formatLength = DigitsFormat(format);
        if (!number.TryFormat(destination[length..], out int digits, format[..formatLength], CultureInfo.InvariantCulture))
        {
            return false;
        }

        length += digits;
        if (_percent)
        {
            if (length == destination.Length)
            {
                return false;
            }

            destination[length++] = (byte)'%';
        }

        if (!AppendLiterals(code.Slice(_suffixStart, _suffixLength), destination, ref length))
        {
            return false;
        }

        written = length;
        return true;
    }

    // "F2", "N2", "F10": the standard format string of the decimals.
    private int DigitsFormat(Span<char> format)
    {
        format[0] = _grouping ? 'N' : 'F';
        if (_decimals < 10)
        {
            format[1] = (char)('0' + _decimals);
            return 2;
        }

        (format[1], format[2]) = ('1', (char)('0' + _decimals - 10));
        return 3;
    }

    // Appends the content of each quoted text of the run.
    private static bool AppendLiterals(ReadOnlySpan<byte> run, Span<byte> destination, ref int length)
    {
        while (!run.IsEmpty)
        {
            int close = run[1..].IndexOf((byte)'"');
            ReadOnlySpan<byte> text = run.Slice(1, close);
            if (text.Length > destination.Length - length)
            {
                return false;
            }

            text.CopyTo(destination[length..]);
            length += text.Length;
            run = run[(close + 2)..];
        }

        return true;
    }

    /// <summary>Writes a value as <c>General</c>: the shortest text that reads back as the same double.</summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The room for the text. It must hold at least 40 bytes, whatever the length of the text; a shorter span makes the method return <see langword="false"/>.</param>
    /// <param name="written">The bytes written.</param>
    /// <returns><see langword="false"/> when the value is not finite or the text does not fit.</returns>
    public static bool TryFormatGeneral(double value, Span<byte> destination, out int written)
    {
        written = 0;
        if (!double.IsFinite(value) || destination.Length < 40)
        {
            return false;
        }

        Span<byte> shortest = stackalloc byte[32];
        if (!value.TryFormat(shortest, out int length, default, CultureInfo.InvariantCulture))
        {
            return false;
        }

        shortest = shortest[..length];
        int e = shortest.IndexOf((byte)'E');
        if (e < 0)
        {
            shortest.CopyTo(destination);
            written = length;
            return true;
        }

        return TryExpand(shortest[..e], shortest[(e + 1)..], destination, out written) || CopyAsIs(shortest, destination, out written);
    }

    private static bool CopyAsIs(ReadOnlySpan<byte> text, Span<byte> destination, out int written)
    {
        text.CopyTo(destination);
        written = text.Length;
        return true;
    }

    // "6.98914497899174E-05" becomes "0.0000698914497899174". An exponent outside the range stays as it is.
    private static bool TryExpand(ReadOnlySpan<byte> mantissa, ReadOnlySpan<byte> exponentText, Span<byte> destination, out int written)
    {
        written = 0;
        if (!Utf8Parser.TryParse(exponentText, out int exponent, out int used) || used != exponentText.Length || exponent is < MinGeneralExponent or > MaxGeneralExponent)
        {
            return false;
        }

        int length = 0;
        if (mantissa[0] == (byte)'-')
        {
            destination[length++] = (byte)'-';
            mantissa = mantissa[1..];
        }

        int dot = mantissa.IndexOf((byte)'.');
        Span<byte> digits = stackalloc byte[24];
        int count = 0;
        foreach (byte b in mantissa)
        {
            if (b != (byte)'.')
            {
                digits[count++] = b;
            }
        }

        int point = (dot < 0 ? mantissa.Length : dot) + exponent;
        if (point <= 0)
        {
            "0."u8.CopyTo(destination[length..]);
            length += 2;
            destination.Slice(length, -point).Fill((byte)'0');
            length += -point;
            digits[..count].CopyTo(destination[length..]);
            length += count;
        }
        else if (point >= count)
        {
            digits[..count].CopyTo(destination[length..]);
            length += count;
            destination.Slice(length, point - count).Fill((byte)'0');
            length += point - count;
        }
        else
        {
            digits[..point].CopyTo(destination[length..]);
            length += point;
            destination[length++] = (byte)'.';
            digits[point..count].CopyTo(destination[length..]);
            length += count - point;
        }

        written = length;
        return true;
    }
}
