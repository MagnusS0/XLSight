using PptSight.Internal.Xml;

namespace PptSight.Internal.Slides;

/// <summary>
/// The shape-header routine. It reads the <c>nvXxPr</c> child of a shape: the hidden flag of <c>cNvPr</c> and the
/// placeholder of <c>nvPr</c>. It never reads <c>xfrm</c>, shape style or <c>spPr</c>, because the <c>nvXxPr</c> element
/// comes first and the routine stops at its end. The bits of <see cref="ShapeNeeds"/> switch on extra reads inside the header.
/// </summary>
internal static class ShapeHeaderReader
{
    /// <summary>Reads the header of the shape that the reader's current start event opened.</summary>
    /// <param name="reader">The reader, on the start event of the shape.</param>
    /// <param name="needs">What the consumer needs beyond the hidden flag and the placeholder.</param>
    /// <param name="header">The header to fill.</param>
    /// <param name="description">Receives the alt text and the media relationship ids when <paramref name="needs"/> asks for them. It is cleared first.</param>
    /// <returns>
    /// <see langword="true"/> when the shape has no <c>nvXxPr</c> child first, so the reader now stands on the first event of its content.
    /// <see langword="false"/> when the reader stands on the end of <c>nvXxPr</c>, or on the end of the input.
    /// </returns>
    public static bool Read(OoxmlReader reader, ShapeNeeds needs, ref ShapeHeader header, ShapeDescription? description = null)
    {
        description?.Clear();
        int shapeDepth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            return false;
        }

        // White space between the start tag and the first child is a text event, as in indented files.
        do
        {
            if (!reader.Read())
            {
                return false;
            }
        }
        while (reader.Kind == OoxmlEventKind.Text);

        if (reader.Kind == OoxmlEventKind.Start && reader.Depth == shapeDepth + 1 && IsNonVisualElement(reader))
        {
            ReadNonVisual(reader, shapeDepth + 1, needs, ref header, description);
            return false;
        }

        return true;
    }

    // nvSpPr, nvPicPr, nvGraphicFramePr, nvGrpSpPr and nvCxnSpPr. ContentPart has nvContentPartPr, which carries no placeholder.
    private static bool IsNonVisualElement(OoxmlReader reader)
    {
        if (reader.Namespace != NsClass.P)
        {
            return false;
        }

        ReadOnlySpan<byte> name = reader.LocalName;
        return name.StartsWith("nv"u8) && name.EndsWith("Pr"u8);
    }

    private static void ReadNonVisual(OoxmlReader reader, int depth, ShapeNeeds needs, ref ShapeHeader header, ShapeDescription? description)
    {
        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.End)
            {
                if (reader.Depth == depth)
                {
                    return;
                }

                continue;
            }

            if (reader.Kind != OoxmlEventKind.Start)
            {
                continue;
            }

            if (reader.Depth == depth + 1 && reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual("cNvPr"u8))
            {
                header.IsHidden = reader.TryGetAttribute(NsClass.Unbound, "hidden"u8, out ReadOnlySpan<byte> hidden) && OoxmlValues.IsOn(hidden);
                if (needs.HasFlag(ShapeNeeds.AltText) && description is not null)
                {
                    ReadAltText(reader, depth + 1, ref header, description);
                }
                else
                {
                    reader.SkipChildren();
                }
            }
            else if (reader.Depth == depth + 1 && reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual("nvPr"u8))
            {
                // The children of nvPr come next; the placeholder is one of them.
            }
            else if (reader.Depth == depth + 2 && reader.Namespace == NsClass.P && reader.LocalName.SequenceEqual("ph"u8))
            {
                ReadPlaceholder(reader, ref header);
                reader.SkipChildren();
            }
            else if (needs.HasFlag(ShapeNeeds.Media) && description is not null && TryReadMedia(reader, depth, ref header, description))
            {
                // Read.
            }
            else
            {
                reader.SkipChildren();
            }
        }
    }

    // a:videoFile and a:audioFile of nvPr name the media by r:link. The extension list of nvPr holds p14:media, which names it by r:embed.
    // The method returns false for any other element. It leaves p:extLst and p:ext open, so that the next events are their children.
    private static bool TryReadMedia(OoxmlReader reader, int depth, ref ShapeHeader header, ShapeDescription description)
    {
        ReadOnlySpan<byte> name = reader.LocalName;
        if (reader.Depth == depth + 2 && reader.Namespace == NsClass.A && (name.SequenceEqual("videoFile"u8) || name.SequenceEqual("audioFile"u8)))
        {
            header.Media = name.SequenceEqual("videoFile"u8) ? MediaKind.Video : MediaKind.Audio;
            if (reader.TryGetAttribute(NsClass.R, "link"u8, out ReadOnlySpan<byte> link))
            {
                description.SetLinkId(OoxmlValues.Decoded(link));
            }

            reader.SkipChildren();
            return true;
        }

        if (reader.Namespace == NsClass.P && ((reader.Depth == depth + 2 && name.SequenceEqual("extLst"u8)) || (reader.Depth == depth + 3 && name.SequenceEqual("ext"u8))))
        {
            return true;
        }

        if (reader.Depth == depth + 4 && reader.Namespace == NsClass.P14 && name.SequenceEqual("media"u8))
        {
            if (header.Media == MediaKind.None)
            {
                header.Media = MediaKind.Other;
            }

            if (reader.TryGetAttribute(NsClass.R, "embed"u8, out ReadOnlySpan<byte> embed))
            {
                description.SetEmbedId(OoxmlValues.Decoded(embed));
            }

            reader.SkipChildren();
            return true;
        }

        return false;
    }

    // The description, the title, the click link and the decorative flag of cNvPr. The decorative mark is a child in the extension list, so the element is read to its end.
    private static void ReadAltText(OoxmlReader reader, int depth, ref ShapeHeader header, ShapeDescription description)
    {
        reader.TryGetAttribute(NsClass.Unbound, "descr"u8, out ReadOnlySpan<byte> descr);
        reader.TryGetAttribute(NsClass.Unbound, "title"u8, out ReadOnlySpan<byte> title);
        description.SetAlt(descr, title);
        if (reader.IsEmptyElement)
        {
            return;
        }

        while (reader.Read())
        {
            if (reader.Kind == OoxmlEventKind.End && reader.Depth == depth)
            {
                return;
            }

            if (reader.Kind == OoxmlEventKind.Start && reader.Depth == depth + 1 && reader.Namespace == NsClass.A && reader.LocalName.SequenceEqual("hlinkClick"u8))
            {
                reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> id);
                reader.TryGetAttribute(NsClass.Unbound, "action"u8, out ReadOnlySpan<byte> action);
                description.SetClick(OoxmlValues.Decoded(id), OoxmlValues.Decoded(action));
            }
            else if (reader.Kind == OoxmlEventKind.Start
                && reader.Namespace == NsClass.Adec
                && reader.LocalName.SequenceEqual("decorative"u8)
                && reader.TryGetAttribute(NsClass.Unbound, "val"u8, out ReadOnlySpan<byte> value)
                && OoxmlValues.IsOn(value))
            {
                header.IsDecorative = true;
            }
        }
    }

    private static void ReadPlaceholder(OoxmlReader reader, ref ShapeHeader header)
    {
        header.IsPlaceholder = true;
        if (reader.TryGetAttribute(NsClass.Unbound, "type"u8, out ReadOnlySpan<byte> type))
        {
            header.HasType = true;
            header.Type = ParseType(OoxmlValues.Decoded(type));
        }

        if (!reader.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> idx))
        {
            // The schema default of idx is 0.
            header.HasIndex = true;
            header.Index = 0;
        }
        else if (OoxmlValues.TryParseUInt32(idx, out uint value) && value != ShapeHeader.AbsentIndex)
        {
            header.HasIndex = true;
            header.Index = value;
        }
    }

    private static PlaceholderType ParseType(ReadOnlySpan<byte> type) => type switch
    {
        _ when type.SequenceEqual("title"u8) => PlaceholderType.Title,
        _ when type.SequenceEqual("ctrTitle"u8) => PlaceholderType.CtrTitle,
        _ when type.SequenceEqual("subTitle"u8) => PlaceholderType.SubTitle,
        _ when type.SequenceEqual("body"u8) => PlaceholderType.Body,
        _ when type.SequenceEqual("dt"u8) => PlaceholderType.Date,
        _ when type.SequenceEqual("sldNum"u8) => PlaceholderType.SlideNumber,
        _ when type.SequenceEqual("ftr"u8) => PlaceholderType.Footer,
        _ when type.SequenceEqual("hdr"u8) => PlaceholderType.Header,
        _ when type.SequenceEqual("obj"u8) => PlaceholderType.Obj,
        _ when type.SequenceEqual("chart"u8) => PlaceholderType.Chart,
        _ when type.SequenceEqual("tbl"u8) => PlaceholderType.Table,
        _ when type.SequenceEqual("clipArt"u8) => PlaceholderType.ClipArt,
        _ when type.SequenceEqual("dgm"u8) => PlaceholderType.Diagram,
        _ when type.SequenceEqual("media"u8) => PlaceholderType.Media,
        _ when type.SequenceEqual("sldImg"u8) => PlaceholderType.SlideImage,
        _ when type.SequenceEqual("pic"u8) => PlaceholderType.Picture,
        _ => PlaceholderType.Unknown,
    };
}
