using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

/// <summary>
/// Reads the bullet properties of text styles: <c>a:lstStyle</c> of a shape, <c>p:titleStyle</c>, <c>p:bodyStyle</c> and <c>p:otherStyle</c> of a master,
/// <c>p:defaultTextStyle</c> of a presentation, and <c>a:pPr</c> of a paragraph. Each method consumes the element that the reader stands on, up to its end event.
/// </summary>
internal static class ListStyleReader
{
    private const int MaxStartAt = 32767;

    /// <summary>Reads the levels of a text style. A level that the style does not have is left as it was.</summary>
    /// <param name="reader">The reader, on the start event of the style element.</param>
    /// <param name="levels">The levels, nine of them.</param>
    public static void ReadListStyle(OoxmlReader reader, Span<ListLevel> levels)
    {
        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.End)
            {
                if (reader.Depth == depth)
                {
                    return;
                }
            }
            else if (reader.Kind == OoxmlEventKind.Start)
            {
                if (reader.Depth == depth + 1 && reader.Namespace == NsClass.A && TryLevelIndex(reader.LocalName, out int index))
                {
                    levels[index] = ReadLevel(reader);
                }
                else
                {
                    reader.SkipChildren();
                }
            }
        }
    }

    /// <summary>Reads the bullet of a level (<c>a:lvlNpPr</c>) or of a paragraph (<c>a:pPr</c>).</summary>
    /// <param name="reader">The reader, on the start event of the properties element.</param>
    /// <returns>The bullet, or a level that inherits when the element sets none.</returns>
    public static ListLevel ReadLevel(OoxmlReader reader)
    {
        int depth = reader.Depth;
        ListLevel level = default;
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.End)
            {
                if (reader.Depth == depth)
                {
                    return level;
                }
            }
            else if (reader.Kind == OoxmlEventKind.Start)
            {
                if (reader.Depth == depth + 1 && reader.Namespace == NsClass.A && level.Kind == BulletKind.Inherit)
                {
                    level = ReadBullet(reader);
                }

                reader.SkipChildren();
            }
        }

        return level;
    }

    /// <summary>
    /// Reads the text style of the placeholder that the walker just started: the <c>a:lstStyle</c> of its text body. The walker is driven to the end of the shape.
    /// </summary>
    /// <param name="walker">The walker, after a <see cref="WalkEvent.ShapeStart"/> of a shape.</param>
    /// <param name="levels">The levels to fill.</param>
    public static void ReadShapeListStyle(ShapeTreeWalker walker, Span<ListLevel> levels)
    {
        OoxmlReader reader = walker.Reader;
        while (true)
        {
            switch (walker.Read())
            {
                case WalkEvent.ShapeEnd or WalkEvent.End:
                    return;
                case WalkEvent.Content when reader.Kind == OoxmlEventKind.Start:
                    if (reader.Namespace == NsClass.P && !reader.LocalName.SequenceEqual("txBody"u8))
                    {
                        reader.SkipChildren();
                    }
                    else if (reader.Namespace == NsClass.A)
                    {
                        if (reader.LocalName.SequenceEqual("lstStyle"u8))
                        {
                            ReadListStyle(reader, levels);
                        }
                        else
                        {
                            reader.SkipChildren();
                        }
                    }

                    break;
            }
        }
    }

    private static ListLevel ReadBullet(OoxmlReader reader)
    {
        ReadOnlySpan<byte> name = reader.LocalName;
        if (name.SequenceEqual("buNone"u8))
        {
            return new ListLevel(BulletKind.None, default, default, 0);
        }

        if (name.SequenceEqual("buChar"u8) || name.SequenceEqual("buBlip"u8))
        {
            return new ListLevel(BulletKind.Bullet, default, default, 0);
        }

        if (!name.SequenceEqual("buAutoNum"u8))
        {
            return default;
        }

        NumberFormat format = NumberFormat.Arabic;
        NumberDelimiter delimiter = NumberDelimiter.Period;
        if (reader.TryGetAttribute(NsClass.Unbound, "type"u8, out ReadOnlySpan<byte> type))
        {
            ParseScheme(OoxmlValues.Decoded(type), out format, out delimiter);
        }

        int startAt = 1;
        if (reader.TryGetAttribute(NsClass.Unbound, "startAt"u8, out ReadOnlySpan<byte> raw)
            && OoxmlValues.TryParseNonNegative(raw, out int parsed)
            && parsed is >= 1 and <= MaxStartAt)
        {
            startAt = parsed;
        }

        return new ListLevel(BulletKind.Number, format, delimiter, (ushort)startAt);
    }

    // The numbering schemes of ST_TextAutonumberScheme that have Latin numerals: a format and a delimiter, such as romanLcParenR. A scheme with
    // other numerals (circled digits, East Asian and Hebrew numerals) and the arabic1Minus family number as arabicPeriod.
    private static void ParseScheme(ReadOnlySpan<byte> type, out NumberFormat format, out NumberDelimiter delimiter)
    {
        format = NumberFormat.Arabic;
        delimiter = NumberDelimiter.Period;
        int prefix;
        if (type.StartsWith("arabic"u8))
        {
            prefix = 6;
        }
        else if (type.StartsWith("romanLc"u8))
        {
            (format, prefix) = (NumberFormat.RomanLower, 7);
        }
        else if (type.StartsWith("romanUc"u8))
        {
            (format, prefix) = (NumberFormat.RomanUpper, 7);
        }
        else if (type.StartsWith("alphaLc"u8))
        {
            (format, prefix) = (NumberFormat.AlphaLower, 7);
        }
        else if (type.StartsWith("alphaUc"u8))
        {
            (format, prefix) = (NumberFormat.AlphaUpper, 7);
        }
        else
        {
            return;
        }

        ReadOnlySpan<byte> rest = type[prefix..];
        if (rest.SequenceEqual("ParenR"u8))
        {
            delimiter = NumberDelimiter.ParenRight;
        }
        else if (rest.SequenceEqual("ParenBoth"u8))
        {
            delimiter = NumberDelimiter.ParenBoth;
        }
        else if (rest.SequenceEqual("Plain"u8))
        {
            delimiter = NumberDelimiter.Plain;
        }
        else if (!rest.SequenceEqual("Period"u8))
        {
            // A scheme of the arabic1Minus family: decimal numerals with a period.
            format = NumberFormat.Arabic;
        }
    }

    // lvl1pPr to lvl9pPr to the index 0 to 8.
    private static bool TryLevelIndex(ReadOnlySpan<byte> name, out int index)
    {
        index = name.Length == 7 && name.StartsWith("lvl"u8) && name.EndsWith("pPr"u8) ? name[3] - '1' : -1;
        return index is >= 0 and < ListLevel.Count;
    }
}
