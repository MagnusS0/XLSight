using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds footnotes and endnotes parts, and documents that have them, for tests.</summary>
internal static class NotesXml
{
    private const string FootnotesType = Md.RelationshipNamespace + "/footnotes";
    private const string EndnotesType = Md.RelationshipNamespace + "/endnotes";

    /// <summary>A <c>w:footnote</c> or <c>w:endnote</c> element. A null <paramref name="id"/> leaves out <c>w:id</c>.</summary>
    public static string Note(string? id, string content, bool endnote = false, string? type = null)
    {
        string name = endnote ? "endnote" : "footnote";
        string idAttribute = id is null ? "" : $" w:id=\"{id}\"";
        string typeAttribute = type is null ? "" : $" w:type=\"{type}\"";
        return $"<w:{name}{typeAttribute}{idAttribute}>{content}</w:{name}>";
    }

    /// <summary>A footnote with a paragraph of text.</summary>
    public static string TextNote(int id, string text, bool endnote = false) => Note(id.ToString(System.Globalization.CultureInfo.InvariantCulture), Md.PT(text), endnote);

    /// <summary>A footnote with a paragraph that has no text.</summary>
    public static string BlankNote(int id, bool endnote = false) => Note(id.ToString(System.Globalization.CultureInfo.InvariantCulture), "<w:p/>", endnote);

    /// <summary>The part with the notes of one kind. The root element is <c>w:footnotes</c> or <c>w:endnotes</c>.</summary>
    public static string Part(bool endnote, params string[] notes)
    {
        string root = endnote ? "endnotes" : "footnotes";
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:{root} xmlns:w="{DocxBuilder.TransitionalWordNamespace}" xmlns:r="{Md.RelationshipNamespace}" xmlns:w14="{Md.Word2010Namespace}" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math">{string.Concat(notes)}</w:{root}>""";
    }

    /// <summary>The footnotes part for the given notes.</summary>
    public static string Footnotes(params string[] notes) => Part(endnote: false, notes);

    /// <summary>The endnotes part for the given notes.</summary>
    public static string Endnotes(params string[] notes) => Part(endnote: true, notes);

    /// <summary>The two notes that Word writes first in every notes part, and that are never shown.</summary>
    public static string Separators(bool endnote = false) =>
        Note("-1", "<w:p><w:r><w:separator/></w:r></w:p>", endnote, "separator") + Note("0", "<w:p><w:r><w:continuationSeparator/></w:r></w:p>", endnote, "continuationSeparator");

    /// <summary>The footnotes part with the two separator notes first.</summary>
    public static string SeparatedFootnotes(params string[] notes) => Footnotes(Separators() + string.Concat(notes));

    /// <summary>The endnotes part with the two separator notes first.</summary>
    public static string SeparatedEndnotes(params string[] notes) => Endnotes(Separators(endnote: true) + string.Concat(notes));

    /// <summary>The relationships of the main part: the notes parts and, optionally, the styles and the numbering.</summary>
    private static string MainRelationships(string? footnotesTarget, string? endnotesTarget, (string Id, string Target)[]? links)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        if (footnotesTarget is not null)
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdF\" Type=\"{FootnotesType}\" Target=\"{footnotesTarget}\"/>");
        }

        if (endnotesTarget is not null)
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdE\" Type=\"{EndnotesType}\" Target=\"{endnotesTarget}\"/>");
        }

        foreach ((string id, string target) in links ?? [])
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"{id}\" Type=\"{Md.RelationshipNamespace}/hyperlink\" Target=\"{Md.Xml(target)}\" TargetMode=\"External\"/>");
        }

        return xml.Append("</Relationships>").ToString();
    }

    /// <summary>The relationships part of a notes part, with one external hyperlink for each pair.</summary>
    public static string NoteLinks(params (string Id, string Target)[] links) => Md.HyperlinkRelationships(links);

    /// <summary>
    /// A document with notes parts. A null part is left out of the package, together with its relationship. <paramref name="footnotesTarget"/>
    /// and <paramref name="endnotesTarget"/> change the target of the relationship, for a relationship that points at a missing part or at the main part.
    /// </summary>
    public static byte[] DocxWithNotes(
        string body,
        string? footnotes = null,
        string? endnotes = null,
        string? styles = null,
        string? numbering = null,
        string? footnotesTarget = null,
        string? endnotesTarget = null,
        (string Id, string Target)[]? links = null,
        string? footnoteRelationships = null)
    {
        DocxBuilder builder = DocxBuilder.Standard(Md.DocumentXml(body));
        string? footnotesRelationship = footnotes is null && footnotesTarget is null ? null : footnotesTarget ?? "footnotes.xml";
        string? endnotesRelationship = endnotes is null && endnotesTarget is null ? null : endnotesTarget ?? "endnotes.xml";
        if (footnotesRelationship is not null || endnotesRelationship is not null || links is not null)
        {
            builder.Add("word/_rels/document.xml.rels", MainRelationships(footnotesRelationship, endnotesRelationship, links));
        }

        if (footnoteRelationships is not null)
        {
            builder.Add("word/_rels/footnotes.xml.rels", footnoteRelationships);
        }

        if (footnotes is not null)
        {
            builder.Add("word/footnotes.xml", footnotes);
        }

        if (endnotes is not null)
        {
            builder.Add("word/endnotes.xml", endnotes);
        }

        if (styles is not null)
        {
            builder.Add("word/styles.xml", styles);
        }

        if (numbering is not null)
        {
            builder.Add("word/numbering.xml", numbering);
        }

        return builder.ToBytes();
    }

    /// <summary>A run with a footnote reference.</summary>
    public static string FootnoteRef(int id, string runProperties = "") => $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}<w:footnoteReference w:id=\"{id}\"/></w:r>";

    /// <summary>A run with an endnote reference.</summary>
    public static string EndnoteRef(int id, string runProperties = "") => $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}<w:endnoteReference w:id=\"{id}\"/></w:r>";

    /// <summary>The same document as <see cref="DocxWithNotes"/> without any notes part, for the comparison of two conversions.</summary>
    public static byte[] DocxWithoutNotes(string body, string? styles = null, string? numbering = null) =>
        DocxWithNotes(body, footnotes: null, endnotes: null, styles, numbering);
}
